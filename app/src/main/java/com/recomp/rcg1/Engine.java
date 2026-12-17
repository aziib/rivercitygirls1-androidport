package com.recomp.rcg1;

import android.content.Context;
import android.os.Process;
import android.util.Log;
import android.view.Surface;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** Runs the game's own code on the Mono runtime, on one thread that lives as long as the app. */
final class Engine {
    private static native String boot(String framework, String original, String game, String libs, String obb, String save, String initializers, int scene);
    private static native String step(double seconds, int[] poll);
    private static native String context();
    private static native void window(Surface s);
    private static native String report();
    private static native void quiet(boolean on);
    private static native void logTo(String path);
    static native void say(String text);

    static volatile String status = "";
    static volatile boolean paused;
    static volatile boolean drawing;
    static volatile int fps = 60;
    private static Thread thread;
    private static final Object lock = new Object();
    private static Surface wanted;
    private static boolean changed;

    /** Gives the engine a window, or takes it away and waits until the engine has let go of it. */
    static void surface(Surface s) {
        synchronized (lock) {
            wanted = s; changed = true; lock.notifyAll();
            long end = System.currentTimeMillis() + 2000;
            try { while (s == null && changed && drawing && System.currentTimeMillis() < end) lock.wait(50); } catch (InterruptedException ignored) { }
        }
    }
    private static void takeSurface() {
        synchronized (lock) { if (!changed) return; window(wanted); drawing = wanted != null; changed = false; lock.notifyAll(); }
    }

    /** Folder with the game's prepared libraries. */
    static volatile boolean ended;

    /** Keeps the engine's messages in a file, so a problem on a device can be looked at later. */
    private static void startLog(Context c) {
        logTo(new File(c.getExternalFilesDir(null), "log.txt").getPath());
        say(android.os.Build.MANUFACTURER + " " + android.os.Build.MODEL + ", Android " + android.os.Build.VERSION.RELEASE);
    }

    static synchronized void start(Context context, File obb, File saves) {
        if (thread != null) return;
        Context c = context.getApplicationContext();
        thread = new Thread(null, () -> run(c, obb, saves), "game", 64 << 20);
        thread.start();
    }

    /** A folder of prepared libraries copied in by hand, used while developing. */
    private static File devDir(Context c) { File d = new File(c.getExternalFilesDir(null), "engine"); return new File(d, "RcgEngine.dll").isFile() ? d : null; }

    /** Copies the game's own code out of the OBB once per OBB and app version. */
    private static File original(Context c, File obb, File game) throws IOException {
        File dir = new File(c.getFilesDir(), "original"), stamp = new File(dir, "stamp");
        String want = new File(c.getPackageCodePath()).lastModified() + " " + obb.length() + " " + obb.lastModified();
        if (stamp.isFile() && want.equals(new String(java.nio.file.Files.readAllBytes(stamp.toPath())))) return dir;
        for (File d : new File[]{dir, game}) { File[] old = d.listFiles(); if (old != null) for (File f : old) f.delete(); d.mkdirs(); }
        try (java.util.zip.ZipFile z = new java.util.zip.ZipFile(obb)) {
            for (java.util.Enumeration<? extends java.util.zip.ZipEntry> e = z.entries(); e.hasMoreElements(); ) {
                java.util.zip.ZipEntry x = e.nextElement();
                if (!x.getName().startsWith("assets/Managed/")) continue;
                String n = new File(x.getName()).getName();
                try (InputStream in = z.getInputStream(x); OutputStream out = new FileOutputStream(new File(dir, n))) { in.transferTo(out); }
            }
        }
        java.nio.file.Files.write(stamp.toPath(), want.getBytes());
        return dir;
    }

    private static void run(Context c, File obb, File saves) {
        try {
            Process.setThreadPriority(Process.THREAD_PRIORITY_DISPLAY);
            status = "Preparing the runtime";
            File fw = framework(c), dev = devDir(c), game = dev != null ? dev : new File(c.getFilesDir(), "game"), original = dev != null ? null : original(c, obb, game);
            System.loadLibrary("System.Security.Cryptography.Native.Android");
            System.loadLibrary("monosgen-2.0");
            System.loadLibrary("rcghost");
            startLog(c);
            status = original != null && !new File(game, "done").exists() ? "Preparing the game code (first start only)" : "Starting the game";
            String g = context();
            if (g != null) { status = g; return; }
            long t = System.nanoTime();
            String e = boot(fw.getPath(), original == null ? null : original.getPath(), game.getPath(), c.getApplicationInfo().nativeLibraryDir, obb.getPath(), saves.getParent(), new File(game, "RuntimeInitializeOnLoads.json").getPath(), 0);
            if (e != null) { status = "The game could not start: " + e; return; }
            say("boot took " + (System.nanoTime() - t) / 1000000 + " ms");
            long last = System.nanoTime(), shown = last, work = 0;
            int frames = 0;
            boolean held = false;
            while (true) {
                long now = System.nanoTime();
                takeSurface();
                boolean hold = paused || !drawing || Bridge.menuOpen();
                if (hold != held) quiet(held = hold);
                if (hold) { Thread.sleep(20); last = System.nanoTime(); continue; }
                e = step((now - last) / 1e9, Bridge.poll());
                last = now;
                if ("quit".equals(e)) break;
                long end = System.nanoTime();
                work += end - now;
                frames++;
                if (end - shown > 5000000000L) {
                    status = report() + String.format("%.1f frames/s, %.1f ms of work per frame", frames * 1e9 / (end - shown), work / 1e6 / frames);
                    if (frames > 0) say(status);
                    shown = end; work = 0; frames = 0;
                }
                long rest = 960000000L / fps - (System.nanoTime() - now);
                if (rest > 0) Thread.sleep(rest / 1000000, (int) (rest % 1000000));
            }
            ended = true;
        } catch (Throwable e) {
            Log.e("RcgEngine", "stopped", e);
            try { say("stopped: " + Log.getStackTraceString(e)); } catch (UnsatisfiedLinkError ignored) { }
            status = "The game stopped: " + e;
        }
    }

    /** Unpacks the runtime's own libraries once per app version. */
    private static File framework(Context c) throws IOException {
        File dir = new File(c.getFilesDir(), "framework"), done = new File(dir, "done-" + new File(c.getPackageCodePath()).lastModified());
        if (done.exists()) return dir;
        File[] old = dir.listFiles();
        if (old != null) for (File f : old) f.delete();
        dir.mkdirs();
        byte[] b = new byte[65536];
        new File(dir, "engine").mkdirs();
        for (String n : c.getAssets().list("framework")) {
            if (n.equals("engine")) continue;
            try (InputStream in = c.getAssets().open("framework/" + n); OutputStream out = new FileOutputStream(new File(dir, n.startsWith("Rcg") ? "engine/" + n : n))) {
                for (int r; (r = in.read(b)) > 0; ) out.write(b, 0, r);
            }
        }
        done.createNewFile();
        return dir;
    }
}
