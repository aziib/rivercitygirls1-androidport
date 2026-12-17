#pragma once
/* LZ4 raw block compressor with hash chains and lazy matching, for blocks of at most 128 KB. Plus a checked decoder. */
#include <stdint.h>
#include <string.h>
enum { LZ_BITS = 15, LZ_MAX = 1 << 17, LZ_TRIES = 256 };
typedef struct { int32_t head[1 << LZ_BITS]; int32_t prev[LZ_MAX]; } lz_ctx;
static uint32_t lz_r32(const uint8_t *p) { uint32_t v; memcpy(&v, p, 4); return v; }
static uint32_t lz_hash(const uint8_t *p) { return lz_r32(p) * 2654435761u >> (32 - LZ_BITS); }

static void lz_insert(lz_ctx *c, const uint8_t *s, int i, int n) {
    if (i + 4 > n) return;
    uint32_t h = lz_hash(s + i); c->prev[i] = c->head[h]; c->head[h] = i;
}
/* Longest match for position i, which must not be in the table yet. Matches end 5 bytes before the end, as the format requires. */
static int lz_find(const lz_ctx *c, const uint8_t *s, int i, int n, int best, int *from) {
    int max = n - 5 - i;
    if (max < 4) return 0;
    int found = 0;
    for (int p = c->head[lz_hash(s + i)], t = LZ_TRIES; p >= 0 && i - p <= 65535 && t--; p = c->prev[p]) {
        if (best >= max) break;
        if (best && s[p + best] != s[i + best]) continue;
        if (lz_r32(s + p) != lz_r32(s + i)) continue;
        int l = 4;
        while (l + 8 <= max) { uint64_t a, b; memcpy(&a, s + p + l, 8); memcpy(&b, s + i + l, 8); if (a != b) { l += __builtin_ctzll(a ^ b) >> 3; goto done; } l += 8; }
        while (l < max && s[p + l] == s[i + l]) l++;
    done:
        if (l > best) { best = l; *from = p; found = l; }
    }
    return found;
}
static uint8_t *lz_len(uint8_t *o, int v) { for (; v >= 255; v -= 255) *o++ = 255; *o++ = (uint8_t)v; return o; }

/* dst needs n + n / 255 + 16 bytes. */
static int lz_compress(lz_ctx *c, const uint8_t *s, int n, uint8_t *dst) {
    memset(c->head, -1, sizeof c->head);
    uint8_t *o = dst; int i = 0, anchor = 0;
    while (i < n - 12) {
        int from = 0, len = lz_find(c, s, i, n, 0, &from);
        lz_insert(c, s, i, n);
        if (len < 4) { i++; continue; }
        while (i + 1 < n - 12) {                       /* a longer match one byte later is worth a literal */
            int f2 = 0, l2 = lz_find(c, s, i + 1, n, len, &f2);
            if (l2 <= len) break;
            i++; lz_insert(c, s, i, n); len = l2; from = f2;
        }
        int lit = i - anchor, m = len - 4, off = i - from;
        *o++ = (uint8_t)((lit < 15 ? lit : 15) << 4 | (m < 15 ? m : 15));
        if (lit >= 15) o = lz_len(o, lit - 15);
        memcpy(o, s + anchor, lit); o += lit;
        *o++ = (uint8_t)off; *o++ = (uint8_t)(off >> 8);
        if (m >= 15) o = lz_len(o, m - 15);
        for (int k = i + 1; k < i + len; k++) lz_insert(c, s, k, n);
        i += len; anchor = i;
    }
    int lit = n - anchor;
    *o++ = (uint8_t)((lit < 15 ? lit : 15) << 4);
    if (lit >= 15) o = lz_len(o, lit - 15);
    memcpy(o, s + anchor, lit);
    return (int)(o + lit - dst);
}

/* Returns the decoded size, or -1 if the data is invalid. */
static int lz_decompress(const uint8_t *s, int n, uint8_t *d, int cap) {
    const uint8_t *e = s + n; int o = 0;
    while (s < e) {
        int t = *s++, l = t >> 4, b;
        if (l == 15) do { if (s >= e) return -1; l += b = *s++; } while (b == 255);
        if (l > e - s || l > cap - o) return -1;
        memcpy(d + o, s, l); s += l; o += l;
        if (s == e) return o;
        if (e - s < 2) return -1;
        int off = s[0] | s[1] << 8; s += 2; l = (t & 15) + 4;
        if ((t & 15) == 15) do { if (s >= e) return -1; l += b = *s++; } while (b == 255);
        if (!off || off > o || l > cap - o) return -1;
        for (; l--; o++) d[o] = d[o - off];
    }
    return -1;
}
