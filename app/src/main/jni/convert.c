// Turns the PC game's files into the form the OBB uses, on all processor cores.
#include <jni.h>
#include <pthread.h>
#include <stdatomic.h>
#include <unistd.h>
#include <fcntl.h>
#include <sys/mman.h>
#include <sys/stat.h>
typedef struct { atomic_llong next; long long n, step; void (*f)(void *, long long, long long); void *p; } crew;
static void *worker(void *v) { crew *c = v; for (;;) { long long a = atomic_fetch_add(&c->next, c->step); if (a >= c->n) return NULL; long long b = a + c->step; c->f(c->p, a, b < c->n ? b : c->n); } }
static void parallel(long long n, long long step, void (*f)(void *, long long, long long), void *p) {
    crew c = { 0, n, step, f, p }; pthread_t t[15]; int k = (int)sysconf(_SC_NPROCESSORS_ONLN) - 1, made = 0;
    if (k > 15) k = 15;
    if (n > step) for (int i = 0; i < k; i++) if (!pthread_create(&t[made], NULL, worker, &c)) made++;
    worker(&c);
    for (int i = 0; i < made; i++) pthread_join(t[i], NULL);
}
#include "bank.h"
#include "lz4hc.h"
enum { BLOCK = 131072, ROOM = BLOCK + BLOCK / 255 + 16 };

typedef struct { const uint8_t *in; int n; uint8_t *out; jint *sizes; atomic_int bad; } squeeze;
static void squeeze_blocks(void *p, long long a, long long b) {
    squeeze *s = p; lz_ctx *c = malloc(sizeof *c); uint8_t *check = malloc(BLOCK);
    if (!c || !check) s->bad = 1;
    else for (long long i = a; i < b; i++) {
        int from = (int)i * BLOCK, n = s->n - from < BLOCK ? s->n - from : BLOCK; uint8_t *o = s->out + i * ROOM;
        int z = lz_compress(c, s->in + from, n, o);
        if (lz_decompress(o, z, check, n) != n || memcmp(check, s->in + from, n)) s->bad = 1;
        if (z >= n) { memcpy(o, s->in + from, n); z = n; }   // stored as it is
        s->sizes[i] = z;
    }
    free(c); free(check);
}
/* Compresses n bytes in blocks of 128 KB; block i starts at i * ROOM in out. Every block is unpacked again and compared. */
JNIEXPORT jboolean JNICALL Java_com_recomp_rcg1_Converter_squeeze(JNIEnv *e, jclass k, jbyteArray in, jint n, jbyteArray out, jintArray sizes) {
    squeeze s = { 0 }; s.n = n;
    s.in = (uint8_t *)(*e)->GetByteArrayElements(e, in, NULL); s.out = (uint8_t *)(*e)->GetByteArrayElements(e, out, NULL); s.sizes = (*e)->GetIntArrayElements(e, sizes, NULL);
    parallel((n + BLOCK - 1) / BLOCK, 4, squeeze_blocks, &s);
    (*e)->ReleaseByteArrayElements(e, in, (jbyte *)s.in, JNI_ABORT); (*e)->ReleaseByteArrayElements(e, out, (jbyte *)s.out, 0); (*e)->ReleaseIntArrayElements(e, sizes, s.sizes, 0);
    return !s.bad;
}

/* Converts one sound bank file. Returns NULL, or what went wrong. */
JNIEXPORT jstring JNICALL Java_com_recomp_rcg1_Converter_bank(JNIEnv *e, jclass k, jstring from, jstring to) {
    const char *f = (*e)->GetStringUTFChars(e, from, NULL), *t = (*e)->GetStringUTFChars(e, to, NULL), *err = "cannot read the sound bank";
    int fd = open(f, O_RDONLY); struct stat st;
    if (fd >= 0 && !fstat(fd, &st) && st.st_size > 12) {
        u8 *b = mmap(NULL, st.st_size, PROT_READ, MAP_PRIVATE, fd, 0);
        if (b != MAP_FAILED) {
            size_t n; u8 *o = bank_convert(b, st.st_size, &n, &err);
            if (o) {
                int w = open(t, O_WRONLY | O_CREAT | O_TRUNC, 0660); size_t done = 0; ssize_t r = 1;
                while (w >= 0 && done < n && (r = write(w, o + done, n - done)) > 0) done += r;
                if (w < 0 || close(w) || done < n) err = "cannot write the sound bank";
                free(o);
            }
            munmap(b, st.st_size);
        }
    }
    if (fd >= 0) close(fd);
    (*e)->ReleaseStringUTFChars(e, from, f); (*e)->ReleaseStringUTFChars(e, to, t);
    return err ? (*e)->NewStringUTF(e, err) : NULL;
}
