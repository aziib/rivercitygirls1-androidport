package com.recomp.rcg1;

import android.content.Context;
import android.os.Build;
import android.os.CombinedVibration;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import java.io.File;

/** State shared with the game's managed code, which polls it once per frame over JNI. */
public final class Bridge {
    static final int A = 1, B = 2, X = 4, Y = 8, LB = 16, RB = 32, LT = 64, RT = 128, START = 256, SELECT = 512,
            UP = 1024, DOWN = 2048, LEFT = 4096, RIGHT = 8192;

    private static volatile int keys, axes, touch;
    private static volatile int cheats, fps = 60, layout, vibration;
    private static volatile boolean companion, menuOpen, quit, swaps;
    private static int oneShots;
    private static volatile int lastPad = -1;
    private static Context app;

    static void apply(Context c) {
        app = c.getApplicationContext();
        Prefs p = new Prefs(c);
        cheats = p.cheats(); fps = p.fps(); layout = p.layout(); swaps = p.swaps(); vibration = p.vibration(); companion = p.companion();
    }

    // Called by managed code.
    public static int buttons() { return menuOpen ? 0 : swap(keys | axes, swaps) | touch; }
    static synchronized int takeOneShots() { int o = oneShots; oneShots = 0; return o; }
    /** Everything the game needs for one frame: buttons, cheats, one-shot cheats, fps, layout, flags (1 companion, 2 paused, 4 quit). */
    public static int[] poll() {
        return new int[]{buttons(), cheats, takeOneShots(), fps, layout, (companion ? 1 : 0) | (menuOpen ? 2 : 0) | (quit ? 4 : 0)};
    }
    public static String obbPath() { File f = Obb.find(app, new Prefs(app)).file; return f == null ? null : f.getPath(); }
    public static String saveRoot() { return new Prefs(app).saveDir().getParent(); }

    public static void vibrate(float intensity, int ms) {
        if (vibration == Prefs.VIB_OFF || app == null || ms <= 0 || intensity <= 0) return;
        VibrationEffect e = VibrationEffect.createOneShot(Math.min(ms, 5000), Math.max(1, Math.min(255, Math.round(intensity * 255))));
        // The built-in pad of a handheld often has no motor of its own; the device's motor is in the same grip.
        if (vibration == Prefs.VIB_DEVICE || !hasMotor(InputDevice.getDevice(lastPad))) {
            Vibrator v = app.getSystemService(Vibrator.class);
            if (v != null && v.hasVibrator()) v.vibrate(e);
            return;
        }
        InputDevice d = InputDevice.getDevice(lastPad);
        if (d == null) return;
        if (Build.VERSION.SDK_INT >= 31) {
            if (d.getVibratorManager().getVibratorIds().length > 0) d.getVibratorManager().vibrate(CombinedVibration.createParallel(e));
        } else if (d.getVibrator().hasVibrator()) d.getVibrator().vibrate(e);
    }

    private static boolean hasMotor(InputDevice d) {
        return d != null && (Build.VERSION.SDK_INT >= 31 ? d.getVibratorManager().getVibratorIds().length > 0 : d.getVibrator().hasVibrator());
    }

    static synchronized void fire(Cheat c) { oneShots |= c.bit(); }
    static void touch(int mask) { touch = mask; }
    static void setMenuOpen(boolean o) { menuOpen = o; if (o) release(); }
    static boolean menuOpen() { return menuOpen; }
    static void setQuit(boolean q) { quit = q; }
    static void release() { keys = axes = touch = 0; }

    /** Nintendo mode swaps the physical A/B and X/Y, so each letter acts where a Switch pad has it. See Prefs.swaps. */
    static int swap(int m, boolean on) {
        if (!on) return m;
        return m & ~(A | B | X | Y) | (m & A) << 1 | (m & B) >> 1 | (m & X) << 1 | (m & Y) >> 1;
    }

    /** In Android menus the A letter confirms and B goes back, following the same swap. */
    static KeyEvent menuKey(KeyEvent e, boolean swap) {
        int b = swap(bitFor(e.getKeyCode()), swap);
        if (b != A && b != B) return e;
        return new KeyEvent(e.getDownTime(), e.getEventTime(), e.getAction(), b == A ? KeyEvent.KEYCODE_DPAD_CENTER : KeyEvent.KEYCODE_BACK,
                e.getRepeatCount(), e.getMetaState(), e.getDeviceId(), e.getScanCode(), e.getFlags(), e.getSource());
    }

    static boolean isPad(InputDevice d) {
        if (d == null || d.isVirtual()) return false;
        int s = d.getSources();
        return (s & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD || (s & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK;
    }

    static boolean padConnected() {
        for (int id : InputDevice.getDeviceIds()) if (isPad(InputDevice.getDevice(id))) return true;
        return false;
    }

    static int bitFor(int keyCode) {
        switch (keyCode) {
            case KeyEvent.KEYCODE_BUTTON_A: return A;
            case KeyEvent.KEYCODE_BUTTON_B: return B;
            case KeyEvent.KEYCODE_BUTTON_X: return X;
            case KeyEvent.KEYCODE_BUTTON_Y: return Y;
            case KeyEvent.KEYCODE_BUTTON_L1: return LB;
            case KeyEvent.KEYCODE_BUTTON_R1: return RB;
            case KeyEvent.KEYCODE_BUTTON_L2: return LT;
            case KeyEvent.KEYCODE_BUTTON_R2: return RT;
            case KeyEvent.KEYCODE_BUTTON_START: return START;
            case KeyEvent.KEYCODE_BUTTON_SELECT: return SELECT;
            case KeyEvent.KEYCODE_DPAD_UP: return UP;
            case KeyEvent.KEYCODE_DPAD_DOWN: return DOWN;
            case KeyEvent.KEYCODE_DPAD_LEFT: return LEFT;
            case KeyEvent.KEYCODE_DPAD_RIGHT: return RIGHT;
            default: return 0;
        }
    }

    static boolean key(KeyEvent e) {
        int b = bitFor(e.getKeyCode());
        if (b == 0) return false;
        lastPad = e.getDeviceId();
        if (e.getAction() == KeyEvent.ACTION_DOWN) keys |= b; else if (e.getAction() == KeyEvent.ACTION_UP) keys &= ~b;
        return true;
    }

    static boolean motion(MotionEvent e) {
        if (!e.isFromSource(InputDevice.SOURCE_JOYSTICK) || e.getAction() != MotionEvent.ACTION_MOVE) return false;
        lastPad = e.getDeviceId();
        int m = dirs(e.getAxisValue(MotionEvent.AXIS_X), e.getAxisValue(MotionEvent.AXIS_Y), .35f)
                | dirs(e.getAxisValue(MotionEvent.AXIS_HAT_X), e.getAxisValue(MotionEvent.AXIS_HAT_Y), .5f);
        if (Math.max(e.getAxisValue(MotionEvent.AXIS_LTRIGGER), e.getAxisValue(MotionEvent.AXIS_BRAKE)) > .5f) m |= LT;
        if (Math.max(e.getAxisValue(MotionEvent.AXIS_RTRIGGER), e.getAxisValue(MotionEvent.AXIS_GAS)) > .5f) m |= RT;
        axes = m;
        return true;
    }

    static int dirs(float x, float y, float dead) {
        return (x < -dead ? LEFT : x > dead ? RIGHT : 0) | (y < -dead ? UP : y > dead ? DOWN : 0);
    }
}
