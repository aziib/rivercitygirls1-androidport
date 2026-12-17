package com.recomp.rcg1;

import android.app.Activity;
import android.content.Context;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.Window;
import android.widget.*;
import java.util.function.Consumer;
import java.util.function.IntConsumer;

/** Rows shared by the startup screen and the in-game menu, so both always offer the same settings. */
final class Ui {
    static final int PINK = 0xFFE0307A, YELLOW = 0xFFFFD54F, PANEL = 0xFF2A1B47, TEXT = 0xFFF6EFFF, DIM = 0xFFB9A8D6;
    private final Context c;
    final LinearLayout box;
    Ui(Context c, LinearLayout box) { this.c = c; this.box = box; }

    int dp(float v) { return Math.round(v * c.getResources().getDisplayMetrics().density); }

    private static GradientDrawable fill(int color, float radius, int stroke) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(color); g.setCornerRadius(radius);
        if (stroke > 0) g.setStroke(stroke, YELLOW);
        return g;
    }

    private Drawable bg(int color) {
        StateListDrawable s = new StateListDrawable();
        s.addState(new int[]{android.R.attr.state_focused}, fill(color, dp(10), dp(2)));
        s.addState(new int[]{android.R.attr.state_pressed}, fill(color, dp(10), dp(2)));
        s.addState(new int[]{}, fill(color, dp(10), 0));
        return s;
    }

    TextView text(String t, float sp, int color) {
        TextView v = new TextView(c);
        v.setText(t); v.setTextSize(sp); v.setTextColor(color);
        return v;
    }

    void header(String t) {
        TextView v = text(t, 14, YELLOW);
        v.setTypeface(Typeface.DEFAULT_BOLD);
        v.setPadding(dp(4), dp(14), 0, dp(6));
        box.addView(v);
    }

    TextView note(String t) {
        TextView v = text(t, 12, DIM);
        v.setPadding(dp(4), 0, 0, dp(8));
        box.addView(v);
        return v;
    }

    private void add(View v, int height) {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, height);
        lp.bottomMargin = dp(6);
        box.addView(v, lp);
    }

    private LinearLayout row() {
        LinearLayout r = new LinearLayout(c);
        r.setGravity(Gravity.CENTER_VERTICAL);
        r.setMinimumHeight(dp(48));
        r.setPadding(dp(14), dp(6), dp(14), dp(6));
        r.setBackground(bg(PANEL));
        add(r, -2);
        return r;
    }

    Button button(String t, int color, Runnable go) {
        Button b = new Button(c);
        b.setText(t); b.setAllCaps(false); b.setTextColor(TEXT); b.setTypeface(Typeface.DEFAULT_BOLD);
        b.setBackground(bg(color)); b.setStateListAnimator(null);
        b.setOnClickListener(v -> go.run());
        add(b, dp(48));
        return b;
    }

    /** Steps through its options on tap, or with left and right on a gamepad. */
    void choice(String label, String[] opts, int cur, IntConsumer set) {
        LinearLayout r = row();
        r.setFocusable(true); r.setClickable(true);
        r.addView(text(label, 15, TEXT), new LinearLayout.LayoutParams(0, -2, 1));
        TextView v = text("‹ " + opts[cur] + " ›", 15, YELLOW);
        r.addView(v);
        int[] i = {cur};
        IntConsumer step = d -> {
            i[0] = (i[0] + d + opts.length) % opts.length;
            v.setText("‹ " + opts[i[0]] + " ›");
            set.accept(i[0]);
        };
        r.setOnClickListener(x -> step.accept(1));
        r.setOnKeyListener((x, k, e) -> {
            if (k != KeyEvent.KEYCODE_DPAD_LEFT && k != KeyEvent.KEYCODE_DPAD_RIGHT) return false;
            if (e.getAction() == KeyEvent.ACTION_DOWN) step.accept(k == KeyEvent.KEYCODE_DPAD_RIGHT ? 1 : -1);
            return true;
        });
    }

    Switch toggle(String label, boolean cur, Consumer<Boolean> set) {
        Switch s = new Switch(c);
        s.setText(label); s.setTextSize(15); s.setTextColor(TEXT); s.setChecked(cur);
        s.setMinHeight(dp(48)); s.setPadding(dp(14), 0, dp(14), 0); s.setBackground(bg(PANEL));
        s.setOnCheckedChangeListener((b, on) -> set.accept(on));
        add(s, -2);
        return s;
    }

    void slider(String label, int min, int max, int cur, IntConsumer set) {
        LinearLayout r = row();
        TextView t = text(label + "  " + cur + "%", 15, TEXT);
        r.addView(t, new LinearLayout.LayoutParams(0, -2, 1));
        SeekBar s = new SeekBar(c);
        s.setMin(min); s.setMax(max); s.setProgress(cur); s.setKeyProgressIncrement(5); s.setBackground(bg(0));
        s.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar b, int v, boolean user) { t.setText(label + "  " + v + "%"); set.accept(v); }
            @Override public void onStartTrackingTouch(SeekBar b) { }
            @Override public void onStopTrackingTouch(SeekBar b) { }
        });
        r.addView(s, new LinearLayout.LayoutParams(0, dp(36), 1));
    }

    void settings(Prefs p, Runnable changed) {
        choice("Button layout", Prefs.LAYOUTS, p.layout(), v -> { p.set("layout", v); changed.run(); });
        toggle("Nintendo layout: swap A/B and X/Y on the gamepad", p.swapPad(), v -> { p.set("swapPad", v); changed.run(); });
        choice("Virtual buttons", Prefs.PADS, p.padMode(), v -> { p.set("pad", v); changed.run(); });
        slider("Button opacity", 10, 100, p.opacity(), v -> { p.set("opacity", v); changed.run(); });
        choice("Vibration", Prefs.VIBS, p.vibration(), v -> { p.set("vibration", v); changed.run(); });
        choice("Frame rate", Prefs.FPS, p.fps() == 120 ? 1 : 0, v -> { p.set("fps", v == 1 ? 120 : 60); changed.run(); });
        toggle("AI companion (Player 2)", p.companion(), v -> { p.set("companion", v); changed.run(); });
    }

    void cheats(Prefs p, boolean inGame, Runnable changed) {
        Switch[] s = new Switch[Cheat.values().length];
        for (Cheat ch : Cheat.values()) {
            if (ch.oneShot) {
                if (inGame) button(ch.label, PANEL, () -> { Bridge.fire(ch); Toast.makeText(c, ch.label, Toast.LENGTH_SHORT).show(); });
                continue;
            }
            s[ch.ordinal()] = toggle(ch.label, p.cheat(ch), on -> {
                p.setCheat(ch, on);
                Cheat other = ch == Cheat.TURBO ? Cheat.SLOW_MOTION : ch == Cheat.SLOW_MOTION ? Cheat.TURBO : null;
                if (on && other != null) s[other.ordinal()].setChecked(false);
                changed.run();
            });
        }
        if (!inGame) note("+500 XP and +1000 money are buttons in the in-game menu.");
    }

    static void immersive(Activity a) { immersive(a.getWindow()); }

    static void immersive(Window w) {
        w.getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_FULLSCREEN
                | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
    }
}
