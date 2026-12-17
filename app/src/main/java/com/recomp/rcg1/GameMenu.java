package com.recomp.rcg1;

import android.app.Activity;
import android.app.Dialog;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;

/** The back-button menu shown over the game, which is paused while this is open. */
final class GameMenu extends Dialog {
    private final Prefs prefs;
    private final Runnable changed, quit;
    private boolean sub;

    GameMenu(Activity a, Prefs p, Runnable changed, Runnable quit) {
        super(a, R.style.App);
        prefs = p;
        this.changed = changed;
        this.quit = quit;
        getWindow().setBackgroundDrawableResource(android.R.color.transparent);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
        getWindow().setDimAmount(.5f);
        Ui.immersive(getWindow());
        main();
    }

    @Override public boolean dispatchKeyEvent(KeyEvent e) { return super.dispatchKeyEvent(Bridge.menuKey(e, prefs.swaps())); }

    private Ui page(String title, boolean isSub) {
        sub = isSub;
        LinearLayout l = new LinearLayout(getContext());
        l.setOrientation(LinearLayout.VERTICAL);
        Ui ui = new Ui(getContext(), l);
        l.setPadding(ui.dp(18), ui.dp(12), ui.dp(18), ui.dp(12));
        ScrollView s = new ScrollView(getContext());
        s.addView(l);
        s.setBackgroundColor(0xF01B1030);
        FrameLayout f = new FrameLayout(getContext());
        f.addView(s, new FrameLayout.LayoutParams(ui.dp(440), -1, Gravity.CENTER_HORIZONTAL));
        setContentView(f);
        ui.header(title);
        return ui;
    }

    private void main() {
        Ui ui = page("Paused", false);
        ui.button("Resume", Ui.PINK, this::dismiss).requestFocus();
        ui.button("Settings", Ui.PANEL, () -> {
            Ui u = page("Settings", true);
            u.settings(prefs, changed);
            u.button("Back", Ui.PANEL, this::main);
        });
        ui.button("Cheats", Ui.PANEL, () -> {
            Ui u = page("Cheats", true);
            u.cheats(prefs, true, changed);
            u.button("Back", Ui.PANEL, this::main);
        });
        ui.button("Quit game", Ui.PANEL, () -> {
            Ui u = page("Quit game?", true);
            u.note("Progress since your last save will be lost.");
            u.button("Quit", Ui.PINK, quit);
            u.button("Cancel", Ui.PANEL, this::main).requestFocus();
        });
    }

    @Override public void onBackPressed() { if (sub) main(); else dismiss(); }
}
