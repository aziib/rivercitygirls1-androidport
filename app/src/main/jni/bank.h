#pragma once
// Converts the PCM16 samples inside an FMOD Studio bank to FADPCM (3.66:1). Events, names, loops and ids are untouched.
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
typedef uint8_t u8; typedef uint32_t u32; typedef uint64_t u64; typedef int16_t s16;
enum { FRAME = 0x8c, SPF = 256 };
static const int C[5][2] = { {0,0},{60,0},{122,60},{115,52},{98,55} };
static u32 rd(const u8 *p) { u32 v; memcpy(&v, p, 4); return v; }
static void wr(u8 *p, u32 v) { memcpy(p, &v, 4); }
static int clamp16(int v) { return v < -32768 ? -32768 : v > 32767 ? 32767 : v; }

static void frame(const s16 *src, u64 n, int ch, int c, u64 start, u8 *out) {
    int x[SPF];
    for (int i = 0; i < SPF; i++) x[i] = start + i < n ? src[(start + i) * ch + c] : 0;
    int h1 = start >= 1 ? src[(start - 1) * ch + c] : 0, h2 = start >= 2 ? src[(start - 2) * ch + c] : 0;
    u32 coefs = 0, shifts = 0;
    s16 h[2] = { (s16)h1, (s16)h2 };
    memcpy(out + 8, h, 4);
    for (int b = 0; b < 8; b++) {
        u64 best = ~0ull; int bc = 0, bs = 0, b1 = 0, b2 = 0; u8 bn[32] = {0};
        for (int k = 0; k < 5; k++) for (int s = 0; s <= 12; s++) {
            int a1 = h1, a2 = h2; u64 err = 0; u8 nb[32];
            for (int j = 0; j < 32; j++) {
                int t = x[b * 32 + j], pred = a1 * C[k][0] - a2 * C[k][1], step = 64 << s;
                int d = t * 64 - pred, q = (d >= 0 ? d + step / 2 : d - step / 2) / step;
                q = q < -8 ? -8 : q > 7 ? 7 : q;
                int y = clamp16((q * step + pred) >> 6);
                err += (u64)((int64_t)(t - y) * (t - y));
                if (err >= best) break;
                nb[j] = q & 15; a2 = a1; a1 = y;
            }
            if (err < best) { best = err; bc = k; bs = s; b1 = a1; b2 = a2; memcpy(bn, nb, 32); }
        }
        coefs |= (u32)bc << (b * 4); shifts |= (u32)bs << (b * 4); h1 = b1; h2 = b2;
        for (int j = 0; j < 4; j++) { u32 v = 0; for (int i = 0; i < 8; i++) v |= (u32)bn[j * 8 + i] << (i * 4); wr(out + 12 + b * 16 + j * 4, v); }
    }
    wr(out, coefs); wr(out + 4, shifts);
}

typedef struct { const s16 *src; u64 n; int ch; u8 *out; } bank_job;
static void bank_frames(void *p, long long a, long long b) { bank_job *j = p; for (long long k = a; k < b; k++) for (int c = 0; c < j->ch; c++) frame(j->src, j->n, j->ch, c, (u64)k * SPF, j->out + (k * j->ch + c) * FRAME); }

/* Converts a whole bank. Returns a malloc'ed buffer, or NULL with *err set. */
static u8 *bank_convert(u8 *b, size_t len, size_t *size, const char **err) {
    *err = NULL; *size = 0;
    size_t sndh = 0, snd = 0, proj = 0;
    for (size_t o = 12; o + 8 <= len;) {
        u32 s = rd(b + o + 4);
        if (!memcmp(b + o, "LIST", 4)) { proj = o; for (size_t q = o + 12; q + 8 <= o + 8 + s;) { u32 s2 = rd(b + q + 4); if (!memcmp(b + q, "SNDH", 4) && s2 == 12) sndh = q + 8; q += 8 + s2 + (s2 & 1); } }
        if (!memcmp(b + o, "SND ", 4)) snd = o;
        o += 8 + (size_t)s + (s & 1);
    }
    u8 *out = NULL; size_t total;
    if (!snd || !sndh) { out = malloc(len); if (!out) { *err = "out of memory"; return NULL; } memcpy(out, b, len); total = len; }
    else {
        size_t fsb = rd(b + sndh + 4);
        if (memcmp(b + fsb, "FSB5", 4) || rd(b + fsb + 4) != 1 || rd(b + fsb + 24) != 2 || fsb + rd(b + sndh + 8) != len) { *err = "unexpected bank layout"; if (out) free(out); return NULL; }
        u32 ns = rd(b + fsb + 8), sh = rd(b + fsb + 12), nt = rd(b + fsb + 16);
        size_t hs = fsb + 60, data = hs + sh + nt, pos = 0;
        out = calloc(1, data + (len - data) / 3 + (size_t)ns * (FRAME * 64 + 32) + 64);
        if (!out) { *err = "out of memory"; return NULL; }
        memcpy(out, b, data);
        size_t q = hs;
        for (u32 i = 0; i < ns; i++) {
            u64 r; memcpy(&r, b + q, 8);
            static const int CH[4] = { 1, 2, 6, 8 };
            int ch = CH[(r >> 5) & 3]; u64 off = ((r >> 7) & 0x7ffffff) * 32, n = r >> 34;
            if (data + off + n * 2 * ch > len) { *err = "sample out of range"; if (out) free(out); return NULL; }
            u64 nr = (r & ~(0x7ffffffull << 7)) | ((u64)(pos / 32) << 7);
            memcpy(out + q, &nr, 8);
            // Extra chunk 14 holds the number of stacked layers; each layer has its own set of channels.
            size_t e = q + 8; int more = r & 1;
            while (more) { u32 x = rd(b + e); more = x & 1; if (x >> 25 == 14) ch *= (int)rd(b + e + 4); e += 4 + ((x >> 1) & 0xffffff); }
            if (ch < 1 || data + off + n * 2 * ch > len) { *err = "bad layer count"; if (out) free(out); return NULL; }
            const s16 *src = (const s16 *)(b + data + off);
            long long fr = (long long)((n + SPF - 1) / SPF), k;
            bank_job j = { src, n, ch, out + data + pos }; (void)k; parallel(fr, 64, bank_frames, &j);
            pos += (size_t)fr * ch * FRAME; pos = (pos + 31) & ~(size_t)31;
            q = e;
        }
        total = data + pos;
        wr(out + fsb + 20, (u32)pos); wr(out + fsb + 24, 16);
        wr(out + sndh + 8, (u32)(total - fsb)); wr(out + snd + 4, (u32)(total - snd - 8)); wr(out + 4, (u32)(total - 8));
    }
    *size = total;
    return out;
}
