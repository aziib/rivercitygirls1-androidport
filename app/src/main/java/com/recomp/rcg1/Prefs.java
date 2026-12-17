package com.recomp.rcg1;

import android.content.Context;
import android.content.SharedPreferences;
import java.io.File;

final class Prefs {
    static final int NINTENDO = 0, XBOX = 1, PLAYSTATION = 2;
    static final int PAD_OFF = 0, PAD_AUTO = 1, PAD_FORCED = 2;
    static final int VIB_OFF = 0, VIB_DEVICE = 1, VIB_GAMEPAD = 2;

    static final String[] LAYOUTS = {"Nintendo", "Xbox", "PlayStation"};
    static final String[] PADS = {"Disabled", "Auto hide", "Always on"};
    static final String[] VIBS = {"Disabled", "On device", "On gamepad"};
    static final String[] FPS = {"60 fps", "120 fps"};

    private final SharedPreferences sp;
    private final Context ctx;
    private final File defaultSaves;

    Prefs(Context c) {
        ctx = c;
        sp = c.getSharedPreferences("rcg1", Context.MODE_MULTI_PROCESS);
        String known = sp.getString("defaultSaves", "");
        if (known.isEmpty()) {
            File ext = c.getExternalFilesDir(null);
            File shared = ext == null ? null : new File(ext, "_savedata");
            // A folder left behind by an older install can belong to that install and be locked to this one.
            boolean usable = shared != null && (shared.mkdirs() || shared.canWrite());
            known = (usable ? shared : new File(c.getFilesDir(), "_savedata")).getPath();
            set("defaultSaves", known);   // decided once, so saves never appear to move
        }
        defaultSaves = new File(known);
    }

    int layout() { return sp.getInt("layout", NINTENDO); }
    /** Whether the app swaps A/B and X/Y on a real gamepad. Until the player chooses, it does unless the handheld already does. */
    boolean swapPad() { return sp.contains("swapPad") ? sp.getBoolean("swapPad", true) : !handheldSwaps(); }
    boolean swaps() { return layout() == NINTENDO && swapPad(); }

    /** Retroid handhelds have their own "flip button layout" system setting; swapping again on top of it would undo it. */
    private boolean handheldSwaps() {
        try { return android.provider.Settings.System.getInt(ctx.getContentResolver(), "flip_button_layout", 0) == 1; }
        catch (RuntimeException e) { return false; }
    }
    int padMode() { return sp.getInt("pad", PAD_AUTO); }
    int opacity() { return sp.getInt("opacity", 55); }
    int vibration() { return sp.getInt("vibration", VIB_GAMEPAD); }
    int fps() { return sp.getInt("fps", 60); }
    boolean companion() { return sp.getBoolean("companion", true); }
    int cheats() { return sp.getInt("cheats", 0); }
    String obb() { return sp.getString("obb", ""); }
    File saveDir() {
        String s = sp.getString("saveDir", "");
        // Always a subfolder, so importing can never replace the folder the user picked.
        return s.isEmpty() ? defaultSaves : new File(s, "_savedata");
    }

    void set(String k, int v) { sp.edit().putInt(k, v).commit(); }
    void set(String k, boolean v) { sp.edit().putBoolean(k, v).commit(); }
    void set(String k, String v) { sp.edit().putString(k, v).commit(); }

    boolean cheat(Cheat c) { return (cheats() & c.bit()) != 0; }
    void setCheat(Cheat c, boolean on) {
        int m = on ? cheats() | c.bit() : cheats() & ~c.bit();
        // Both write the game clock, so only one can be active.
        if (on && c == Cheat.SLOW_MOTION) m &= ~Cheat.TURBO.bit();
        if (on && c == Cheat.TURBO) m &= ~Cheat.SLOW_MOTION.bit();
        set("cheats", m);
    }
}
