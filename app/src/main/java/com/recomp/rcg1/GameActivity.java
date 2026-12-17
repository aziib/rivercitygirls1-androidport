package com.recomp.rcg1;

import android.app.Activity;
import android.hardware.input.InputManager;
import android.os.Bundle;
import android.view.Display;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.TextView;

/** Hosts the engine view, the virtual pad and the back-button menu. */
public final class GameActivity extends Activity implements InputManager.InputDeviceListener {
    private Prefs prefs;
    private VirtualPad pad;
    private GameMenu menu;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        prefs = new Prefs(this);
        Bridge.setQuit(false);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        FrameLayout root = new FrameLayout(this);
        root.addView(engineView(), new FrameLayout.LayoutParams(-1, -1));
        pad = new VirtualPad(this, this::openMenu);
        root.addView(pad, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
        getSystemService(InputManager.class).registerInputDeviceListener(this, null);
        applySettings();
    }

    /** Shows what the engine is doing until it can draw. Without the game libraries it is only a controls test. */
    private View engineView() {
        TextView t = new TextView(this);
        SurfaceView view = new SurfaceView(this);
        view.getHolder().addCallback(new SurfaceHolder.Callback() {
            @Override public void surfaceCreated(SurfaceHolder h) { }
            @Override public void surfaceChanged(SurfaceHolder h, int format, int w, int hgt) { Engine.surface(h.getSurface()); }
            @Override public void surfaceDestroyed(SurfaceHolder h) { Engine.surface(null); }
        });
        Obb o = Obb.find(this, prefs);
        boolean run = o.ok();
        if (run) Engine.start(this, o.file, prefs.saveDir());
        t.setGravity(Gravity.CENTER);
        t.setTextSize(16);
        t.setTextColor(Ui.DIM);
        t.postOnAnimation(new Runnable() {
            @Override public void run() {
                t.setText(!run ? o.message : Engine.drawing ? "" : Engine.status);
                if (Engine.ended) { leave(); return; }
                if (!isDestroyed()) t.postDelayed(this, 50);
            }
        });
        FrameLayout f = new FrameLayout(this);
        if (run) f.addView(view, new FrameLayout.LayoutParams(-1, -1));
        f.addView(t, new FrameLayout.LayoutParams(-1, -1));
        return f;
    }

    private void applySettings() {
        Bridge.apply(this);
        pad.configure(prefs.layout(), prefs.opacity());
        boolean show = prefs.padMode() == Prefs.PAD_FORCED || prefs.padMode() == Prefs.PAD_AUTO && !Bridge.padConnected();
        if (!show) pad.reset();
        pad.setVisibility(show ? View.VISIBLE : View.GONE);
        Engine.fps = prefs.fps();
        refreshRate(prefs.fps());
    }

    /** Picks the display mode nearest the chosen fps at the current resolution. */
    private void refreshRate(int fps) {
        Display d = getWindowManager().getDefaultDisplay();
        Display.Mode cur = d.getMode(), best = cur;
        for (Display.Mode m : d.getSupportedModes())
            if (m.getPhysicalWidth() == cur.getPhysicalWidth() && m.getPhysicalHeight() == cur.getPhysicalHeight()
                    && Math.abs(m.getRefreshRate() - fps) < Math.abs(best.getRefreshRate() - fps)) best = m;
        WindowManager.LayoutParams lp = getWindow().getAttributes();
        if (lp.preferredDisplayModeId != best.getModeId()) {
            lp.preferredDisplayModeId = best.getModeId();
            getWindow().setAttributes(lp);
        }
    }

    /** Back to the start page. This page has a process of its own, which ends here and frees all of the game's memory. */
    private void leave() {
        Bridge.setQuit(true);
        startActivity(new android.content.Intent(this, MainActivity.class));
        finish();
    }

    private void openMenu() {
        if (menu != null) return;
        Bridge.setMenuOpen(true);
        pad.reset();
        menu = new GameMenu(this, prefs, this::applySettings, this::leave);
        menu.setOnDismissListener(x -> { menu = null; Bridge.setMenuOpen(false); Ui.immersive(this); });
        menu.show();
    }

    @Override protected void onPause() { super.onPause(); Engine.paused = true; }
    @Override protected void onResume() { super.onResume(); Engine.paused = false; }
    @Override public void onBackPressed() { openMenu(); }
    @Override public boolean dispatchKeyEvent(KeyEvent e) { return Bridge.key(e) || super.dispatchKeyEvent(e); }
    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) { return Bridge.motion(e) || super.dispatchGenericMotionEvent(e); }
    @Override public void onWindowFocusChanged(boolean f) { super.onWindowFocusChanged(f); if (f) Ui.immersive(this); else Bridge.release(); }
    @Override public void onInputDeviceAdded(int id) { applySettings(); }
    @Override public void onInputDeviceRemoved(int id) { Bridge.release(); applySettings(); }
    @Override public void onInputDeviceChanged(int id) { }

    @Override protected void onDestroy() {
        getSystemService(InputManager.class).unregisterInputDeviceListener(this);
        if (menu != null) menu.dismiss();
        super.onDestroy();
        if (isFinishing()) android.os.Process.killProcess(android.os.Process.myPid());
    }
}
