package com.recomp.rcg1;

import android.graphics.SurfaceTexture;
import android.media.AudioAttributes;
import android.media.MediaPlayer;
import android.view.Surface;
import java.io.FileInputStream;

/** Plays one film out of the OBB into a texture. The engine calls this from its own thread through the native host. */
final class Film {
    private static final Film[] all = new Film[16];
    private final MediaPlayer player = new MediaPlayer();
    private final SurfaceTexture picture;
    private final Surface surface;
    private volatile boolean ready, ended, fresh, failed;
    private volatile int width, height, length;
    private boolean seen;

    private Film(String path, long at, long size, int texture) throws Exception {
        picture = new SurfaceTexture(texture);
        picture.setOnFrameAvailableListener(t -> fresh = true);
        surface = new Surface(picture);
        player.setOnPreparedListener(p -> { width = p.getVideoWidth(); height = p.getVideoHeight(); length = p.getDuration(); ready = true; });
        player.setOnCompletionListener(p -> ended = true);
        player.setOnErrorListener((p, what, extra) -> { Engine.say("film error " + what + " " + extra); failed = ready = ended = true; return true; });
        player.setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_GAME).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build());
        try (FileInputStream in = new FileInputStream(path)) { player.setDataSource(in.getFD(), at, size); }
        player.setSurface(surface);
        player.prepareAsync();
    }

    /** Returns a number for the film, or -1. */
    static int open(String path, long at, long size, int texture) {
        for (int i = 0; i < all.length; i++) {
            if (all[i] != null) continue;
            try { all[i] = new Film(path, at, size, texture); return i; } catch (Exception e) { Engine.say("film: " + e); return -1; }
        }
        return -1;
    }

    /** 0 state (1 ready, 2 ended, 4 failed, 8 a picture was shown), 1 width, 2 height, 3 length in ms, 4 position in ms. */
    static int get(int id, int what) {
        Film f = all[id];
        if (f == null) return 0;
        switch (what) {
            case 0: return (f.ready ? 1 : 0) | (f.ended ? 2 : 0) | (f.failed ? 4 : 0) | (f.seen ? 8 : 0);
            case 1: return f.width;
            case 2: return f.height;
            case 3: return f.length;
            default: return f.ready && !f.failed ? f.player.getCurrentPosition() : 0;
        }
    }

    /** 0 play, 1 pause, 2 volume, 3 close. */
    static void act(int id, int what, float value) {
        Film f = all[id];
        if (f == null) return;
        try {
            switch (what) {
                case 0: if (f.ready && !f.ended) f.player.start(); break;
                case 1: if (f.ready && f.player.isPlaying()) f.player.pause(); break;
                case 2: f.player.setVolume(value, value); break;
                default: all[id] = null; f.player.release(); f.surface.release(); f.picture.release();
            }
        } catch (IllegalStateException e) { f.failed = f.ended = true; }
    }

    /** Brings the newest picture into the texture. Needs the engine's drawing context. True when there was a new one. */
    static boolean frame(int id, float[] matrix) {
        Film f = all[id];
        if (f == null || !f.fresh) return false;
        f.fresh = false;
        f.picture.updateTexImage();
        f.picture.getTransformMatrix(matrix);
        f.seen = true;
        return true;
    }
}
