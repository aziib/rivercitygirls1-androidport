// Starts the Mono runtime inside the app and calls Rcg.AndroidEntry in RcgEngine.dll. All calls come from one Java thread.
#include <dirent.h>
#include <jni.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
#include <android/log.h>
#include <android/native_window_jni.h>
#include <EGL/egl.h>
#include <EGL/eglext.h>
#include <mono/jit/jit.h>
#include <mono/jit/mono-private-unstable.h>
#include <mono/metadata/appdomain.h>
#include <time.h>
#include <mono/metadata/assembly.h>
#include <mono/metadata/debug-helpers.h>
#include <mono/metadata/exception.h>
#include <mono/metadata/object.h>
#include <mono/metadata/class.h>
#include <mono/utils/mono-logger.h>
/* Messages go to the Android log and to a file, because some devices hide the log of apps. */
static FILE *log_file; static long log_size;
__attribute__((visibility("default"))) void say(const char *s) {
    __android_log_write(ANDROID_LOG_INFO, "RcgEngine", s);
    if (!log_file || log_size > 8 << 20) return;
    struct timespec t; clock_gettime(CLOCK_REALTIME, &t); struct tm m; localtime_r(&t.tv_sec, &m);
    int n = fprintf(log_file, "%02d:%02d:%02d.%03ld %s\n", m.tm_hour, m.tm_min, m.tm_sec, t.tv_nsec / 1000000, s); if (n > 0) log_size += n; fflush(log_file);
}
#define LOG(...) do { char say_[2048]; snprintf(say_, sizeof say_, __VA_ARGS__); say(say_); } while (0)

static JavaVM *vm; static jclass films, bridge; static jmethodID b_vibrate; static jmethodID f_open, f_get, f_act, f_frame;
static MonoDomain *domain;
static MonoMethod *boot, *step, *report, *graphics, *show, *input, *quiet, *settings;
static EGLDisplay dpy; static EGLConfig cfg; static EGLContext ctx; static EGLSurface small, win = EGL_NO_SURFACE; static ANativeWindow *window;

JNIEXPORT void JNICALL Java_com_recomp_rcg1_Engine_logTo(JNIEnv *env, jclass k, jstring path) { const char *p = (*env)->GetStringUTFChars(env, path, NULL); log_file = fopen(p, "w"); (*env)->ReleaseStringUTFChars(env, path, p); }
JNIEXPORT void JNICALL Java_com_recomp_rcg1_Engine_say(JNIEnv *env, jclass k, jstring s) { const char *p = (*env)->GetStringUTFChars(env, s, NULL); say(p); (*env)->ReleaseStringUTFChars(env, s, p); }

static void on_log(const char *d, const char *level, const char *msg, mono_bool fatal, void *u) { LOG("[mono %s] %s", level, msg); }

/* Adds every dll of a folder to the list, as a path in folder "as"; the first folder wins when both have the same file. */
static char *add(char *list, size_t *cap, const char *dir, const char *as, const char *seen_dir) {
    DIR *d = opendir(dir); if (!d) return list;
    for (struct dirent *e; (e = readdir(d));) {
        size_t n = strlen(e->d_name); if (n < 5 || strcmp(e->d_name + n - 4, ".dll")) continue;
        char p[1024]; if (seen_dir) { snprintf(p, sizeof p, "%s/%s", seen_dir, e->d_name); if (!access(p, F_OK)) continue; }
        snprintf(p, sizeof p, "%s/%s:", as, e->d_name);
        while (strlen(list) + strlen(p) + 1 > *cap) list = realloc(list, *cap *= 2);
        strcat(list, p);
    }
    closedir(d); return list;
}
/* Films: called by the engine, answered by Film.java. */
static JNIEnv *here(void) { JNIEnv *e = NULL; (*vm)->GetEnv(vm, (void **)&e, JNI_VERSION_1_6); return e; }
__attribute__((visibility("default"))) int film_open(const char *path, int64_t at, int64_t size, int texture) { JNIEnv *e = here(); jstring p = (*e)->NewStringUTF(e, path); int r = (*e)->CallStaticIntMethod(e, films, f_open, p, (jlong)at, (jlong)size, texture); (*e)->DeleteLocalRef(e, p); return r; }
__attribute__((visibility("default"))) int film_get(int id, int what) { JNIEnv *e = here(); return (*e)->CallStaticIntMethod(e, films, f_get, id, what); }
__attribute__((visibility("default"))) void film_act(int id, int what, float value) { JNIEnv *e = here(); (*e)->CallStaticVoidMethod(e, films, f_act, id, what, value); }
__attribute__((visibility("default"))) int film_frame(int id, float *m) { JNIEnv *e = here(); jfloatArray a = (*e)->NewFloatArray(e, 16); int r = (*e)->CallStaticBooleanMethod(e, films, f_frame, id, a); if (r) (*e)->GetFloatArrayRegion(e, a, 0, 16, m); (*e)->DeleteLocalRef(e, a); return r; }
__attribute__((visibility("default"))) void vibrate(float strength, int ms) { JNIEnv *e = here(); (*e)->CallStaticVoidMethod(e, bridge, b_vibrate, strength, ms); }
static void find_films(JNIEnv *env) {
    bridge = (*env)->NewGlobalRef(env, (*env)->FindClass(env, "com/recomp/rcg1/Bridge")); b_vibrate = (*env)->GetStaticMethodID(env, bridge, "vibrate", "(FI)V");
    (*env)->GetJavaVM(env, &vm); films = (*env)->NewGlobalRef(env, (*env)->FindClass(env, "com/recomp/rcg1/Film")); f_open = (*env)->GetStaticMethodID(env, films, "open", "(Ljava/lang/String;JJI)I");
    f_get = (*env)->GetStaticMethodID(env, films, "get", "(II)I"); f_act = (*env)->GetStaticMethodID(env, films, "act", "(IIF)V"); f_frame = (*env)->GetStaticMethodID(env, films, "frame", "(I[F)Z");
}
static jstring result(JNIEnv *env, MonoObject *r, MonoObject *ex) {
    if (ex) return (*env)->NewStringUTF(env, "an unexpected error in the game code");   // C# catches and reports its own errors
    if (!r) return NULL;
    char *c = mono_string_to_utf8((MonoString *)r); jstring j = (*env)->NewStringUTF(env, c); mono_free(c); return j;
}
static MonoString *str(JNIEnv *env, jstring s) { const char *c = (*env)->GetStringUTFChars(env, s, 0); MonoString *m = mono_string_new(domain, c); (*env)->ReleaseStringUTFChars(env, s, c); return m; }

/* Connects the game's own libraries to the engine. The tool sits next to the runtime's libraries. Leaves a "done" file. */
static jstring link_game(JNIEnv *env, const char *fw, const char *from, const char *to) {
    char done[1024], tool[1024], engine[1024]; snprintf(done, sizeof done, "%s/done", to); if (!access(done, F_OK)) return NULL;
    snprintf(tool, sizeof tool, "%s/Rewire.dll", fw); snprintf(engine, sizeof engine, "%s/engine/RcgEngine.dll", fw);
    MonoAssembly *a = mono_domain_assembly_open(domain, tool); if (!a) { domain = NULL; return (*env)->NewStringUTF(env, "Rewire.dll is missing"); }
    MonoMethod *m = mono_class_get_method_from_name(mono_class_from_name(mono_assembly_get_image(a), "", "Linker"), "Run", 3);
    void *args[] = { mono_string_new(domain, from), mono_string_new(domain, engine), mono_string_new(domain, to) }; MonoObject *ex = NULL, *r = mono_runtime_invoke(m, NULL, args, &ex); if (ex) return result(env, NULL, ex);
    if (r) return result(env, r, NULL); LOG("the game is linked"); FILE *x = fopen(done, "w"); if (x) fclose(x); return NULL;
}

JNIEXPORT jstring JNICALL Java_com_recomp_rcg1_Engine_boot(JNIEnv *env, jclass k, jstring fw, jstring original, jstring game, jstring libs, jstring obb, jstring save, jstring init, jint scene) {
    if (!vm) find_films(env);
    if (!domain) {
        const char *f = (*env)->GetStringUTFChars(env, fw, 0), *g = (*env)->GetStringUTFChars(env, game, 0), *l = (*env)->GetStringUTFChars(env, libs, 0), *o = original ? (*env)->GetStringUTFChars(env, original, 0) : NULL;
        size_t cap = 65536; char *tpa = calloc(1, cap); tpa = add(tpa, &cap, f, f, NULL); if (o) tpa = add(tpa, &cap, o, g, f); else tpa = add(tpa, &cap, g, g, f);
        setenv("HOME", f, 1); setenv("TMPDIR", f, 1); setenv("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1", 1);
        const char *keys[] = { "TRUSTED_PLATFORM_ASSEMBLIES", "NATIVE_DLL_SEARCH_DIRECTORIES", "APP_CONTEXT_BASE_DIRECTORY", "RUNTIME_IDENTIFIER", "System.Globalization.Invariant", "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization" };
        const char *vals[] = { tpa, l, f,
#if __aarch64__
            "android-arm64",
#else
            "android-x64",
#endif
            "true", "true" };
        mono_trace_set_log_handler(on_log, NULL);
        monovm_initialize(6, keys, vals);
        domain = mono_jit_init_version("rcg1", "mobile");
        if (!domain) return (*env)->NewStringUTF(env, "the Mono runtime did not start");
        char p[1024]; if (o) { jstring e = link_game(env, f, o, g); if (e) return e; } snprintf(p, sizeof p, "%s/RcgEngine.dll", g);
        MonoAssembly *a = mono_domain_assembly_open(domain, p);
        if (!a) { domain = NULL; return (*env)->NewStringUTF(env, "RcgEngine.dll is missing"); }
        for (int i = 0; i < 2; i++) { snprintf(p, sizeof p, "%s/%s", g, i ? "RcgAndroid.dll" : "RcgHooks.dll"); if (!access(p, F_OK)) mono_domain_assembly_open(domain, p); }   // cheats and companion
        MonoClass *c = mono_class_from_name(mono_assembly_get_image(a), "Rcg", "AndroidEntry");
        boot = mono_class_get_method_from_name(c, "Boot", 4); step = mono_class_get_method_from_name(c, "Step", 1); report = mono_class_get_method_from_name(c, "Report", 0);
        graphics = mono_class_get_method_from_name(c, "Graphics", 1); show = mono_class_get_method_from_name(c, "Show", 2); input = mono_class_get_method_from_name(c, "Input", 1); quiet = mono_class_get_method_from_name(c, "Quiet", 1); settings = mono_class_get_method_from_name(c, "Settings", 4);
        (*env)->ReleaseStringUTFChars(env, fw, f); (*env)->ReleaseStringUTFChars(env, game, g); (*env)->ReleaseStringUTFChars(env, libs, l);
        LOG("Mono is running");
    }
    { int64_t f = (int64_t)(intptr_t)eglGetProcAddress; void *ga[] = { &f }; MonoObject *ex = NULL; mono_runtime_invoke(graphics, NULL, ga, &ex); if (ex) return result(env, NULL, ex); }
    int32_t sc = scene; void *args[] = { str(env, obb), str(env, save), str(env, init), &sc }; MonoObject *ex = NULL, *r = mono_runtime_invoke(boot, NULL, args, &ex);
    return result(env, r, ex);
}
/* Makes a context with a tiny off-screen surface, so the game can load pictures before its window exists. */
JNIEXPORT jstring JNICALL Java_com_recomp_rcg1_Engine_context(JNIEnv *env, jclass k) {
    dpy = eglGetDisplay(EGL_DEFAULT_DISPLAY); EGLint n = 0;
    const EGLint ca[] = { EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT_KHR, EGL_SURFACE_TYPE, EGL_WINDOW_BIT | EGL_PBUFFER_BIT, EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_NONE }, xa[] = { EGL_CONTEXT_CLIENT_VERSION, 3, EGL_NONE }, pa[] = { EGL_WIDTH, 1, EGL_HEIGHT, 1, EGL_NONE };
    if (!eglInitialize(dpy, NULL, NULL) || !eglChooseConfig(dpy, ca, &cfg, 1, &n) || n < 1) return (*env)->NewStringUTF(env, "this device has no OpenGL ES 3");
    ctx = eglCreateContext(dpy, cfg, EGL_NO_CONTEXT, xa); small = eglCreatePbufferSurface(dpy, cfg, pa);
    if (ctx == EGL_NO_CONTEXT || !eglMakeCurrent(dpy, small, small, ctx)) return (*env)->NewStringUTF(env, "OpenGL ES 3 did not start");
    return NULL;
}
/* Moves drawing to the app's window, or away from it when s is null. */
JNIEXPORT void JNICALL Java_com_recomp_rcg1_Engine_window(JNIEnv *env, jclass k, jobject s) {
    eglMakeCurrent(dpy, small, small, ctx); if (win != EGL_NO_SURFACE) eglDestroySurface(dpy, win); if (window) ANativeWindow_release(window); win = EGL_NO_SURFACE; window = NULL; if (!s) return;
    window = ANativeWindow_fromSurface(env, s); if (window) win = eglCreateWindowSurface(dpy, cfg, window, NULL);
    if (win == EGL_NO_SURFACE || !eglMakeCurrent(dpy, win, win, ctx)) { LOG("window surface failed: %x", eglGetError()); eglMakeCurrent(dpy, small, small, ctx); return; }
    eglSwapInterval(dpy, 1);
}
JNIEXPORT jstring JNICALL Java_com_recomp_rcg1_Engine_step(JNIEnv *env, jclass k, jdouble dt, jintArray poll) {
    jint v[6]; (*env)->GetIntArrayRegion(env, poll, 0, 6, v); { void *a[] = { &v[1], &v[2], &v[4], &v[5] }; MonoObject *x = NULL; mono_runtime_invoke(settings, NULL, a, &x); }
    double d = dt; int32_t b = v[0]; void *ia[] = { &b }, *args[] = { &d }; MonoObject *ex = NULL; mono_runtime_invoke(input, NULL, ia, &ex); ex = NULL; MonoObject *r = mono_runtime_invoke(step, NULL, args, &ex);
    if (!ex && win != EGL_NO_SURFACE) { EGLint w = 0, h = 0; eglQuerySurface(dpy, win, EGL_WIDTH, &w); eglQuerySurface(dpy, win, EGL_HEIGHT, &h); int32_t sw = w, sh = h; void *sa[] = { &sw, &sh }; mono_runtime_invoke(show, NULL, sa, &ex); eglSwapBuffers(dpy, win); }
    return result(env, r, ex);
}
JNIEXPORT void JNICALL Java_com_recomp_rcg1_Engine_quiet(JNIEnv *env, jclass k, jboolean on) { int32_t v = on; void *a[] = { &v }; MonoObject *ex = NULL; if (quiet) mono_runtime_invoke(quiet, NULL, a, &ex); }
JNIEXPORT jstring JNICALL Java_com_recomp_rcg1_Engine_report(JNIEnv *env, jclass k) { MonoObject *ex = NULL, *r = mono_runtime_invoke(report, NULL, NULL, &ex); return result(env, r, ex); }
