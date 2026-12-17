package com.recomp.rcg1;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.view.MotionEvent;
import android.view.View;

/** On-screen stick and buttons. Positions follow the selected layout; the action always follows the letter. */
final class VirtualPad extends View {
    private static final class Btn { int bit, color; String label; float x, y, r; }
    private static final int MENU = 10;
    private final Btn[] btns = new Btn[11];
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Runnable onMenu;
    private float sx, sy, sr, kx, ky;
    private int layout, stickId = -1, held;

    VirtualPad(Context c, Runnable menu) {
        super(c);
        onMenu = menu;
        p.setTextAlign(Paint.Align.CENTER);
        p.setTypeface(Typeface.DEFAULT_BOLD);
    }

    void configure(int lay, int opacity) { layout = lay; setAlpha(opacity / 100f); place(getWidth(), getHeight()); invalidate(); }

    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { place(w, h); }

    private void place(int w, int h) {
        if (w == 0) return;
        boolean nin = layout == Prefs.NINTENDO, ps = layout == Prefs.PLAYSTATION;
        float u = Math.min(h, w * .6f) / 100f;
        sr = 17 * u; sx = kx = 26 * u; sy = ky = h - 28 * u;
        float cx = w - 27 * u, cy = h - 30 * u, d = 13.5f * u, r = 7.5f * u, s = 6 * u;
        int green = 0xFF5ED17A, red = 0xFFFF5A5A, blue = 0xFF5AA9FF, yellow = 0xFFFFD54F;
        if (nin) {
            put(0, Bridge.B, "B", cx, cy + d, r, yellow); put(1, Bridge.A, "A", cx + d, cy, r, red);
            put(2, Bridge.Y, "Y", cx - d, cy, r, green); put(3, Bridge.X, "X", cx, cy - d, r, blue);
        } else {
            put(0, Bridge.A, ps ? "✕" : "A", cx, cy + d, r, ps ? blue : green); put(1, Bridge.B, ps ? "○" : "B", cx + d, cy, r, red);
            put(2, Bridge.X, ps ? "□" : "X", cx - d, cy, r, ps ? 0xFFFF9AD5 : blue); put(3, Bridge.Y, ps ? "△" : "Y", cx, cy - d, r, ps ? 0xFF6FE0B5 : yellow);
        }
        float top = h - 81 * u, low = h - 66 * u;
        put(4, Bridge.LB, nin ? "L" : ps ? "L1" : "LB", 12 * u, low, s, -1);
        put(5, Bridge.LT, nin ? "ZL" : ps ? "L2" : "LT", 12 * u, top, s, -1);
        put(6, Bridge.RB, nin ? "R" : ps ? "R1" : "RB", w - 12 * u, low, s, -1);
        put(7, Bridge.RT, nin ? "ZR" : ps ? "R2" : "RT", w - 12 * u, top, s, -1);
        put(8, Bridge.SELECT, nin ? "−" : ps ? "Share" : "View", w / 2f - 8 * u, h - 8 * u, 5 * u, -1);
        put(9, Bridge.START, nin ? "+" : ps ? "Opt" : "Menu", w / 2f + 8 * u, h - 8 * u, 5 * u, -1);
        put(MENU, 0, "≡", w / 2f, 8 * u, 5 * u, Ui.PINK);
    }

    private void put(int i, int bit, String l, float x, float y, float r, int c) {
        Btn b = new Btn();
        b.bit = bit; b.label = l; b.x = x; b.y = y; b.r = r; b.color = c;
        btns[i] = b;
    }

    @Override protected void onDraw(Canvas c) {
        circle(c, sx, sy, sr, 0x66000000, 0xFFFFFFFF);
        circle(c, kx, ky, sr * .42f, 0xCCFFFFFF, 0xFFFFFFFF);
        for (Btn b : btns) {
            if (b == null) continue;
            boolean on = (held & b.bit) != 0;
            circle(c, b.x, b.y, b.r, on ? b.color : 0x88000000, b.color);
            p.setStyle(Paint.Style.FILL);
            p.setColor(on ? 0xFF1B1030 : b.color);
            p.setTextSize(b.r * (b.label.length() > 2 ? .6f : b.label.length() == 2 ? .85f : 1.05f));
            c.drawText(b.label, b.x, b.y - (p.ascent() + p.descent()) / 2, p);
        }
    }

    private void circle(Canvas c, float x, float y, float r, int fill, int line) {
        p.setStyle(Paint.Style.FILL); p.setColor(fill); c.drawCircle(x, y, r, p);
        p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(r * .07f); p.setColor(line); c.drawCircle(x, y, r, p);
    }

    @Override public boolean onTouchEvent(MotionEvent e) {
        int a = e.getActionMasked(), idx = e.getActionIndex(), id = e.getPointerId(idx);
        if (a == MotionEvent.ACTION_CANCEL) { reset(); return true; }
        if (a == MotionEvent.ACTION_DOWN || a == MotionEvent.ACTION_POINTER_DOWN) {
            float x = e.getX(idx), y = e.getY(idx);
            if (hit(btns[MENU], x, y)) { reset(); onMenu.run(); return true; }
            if (stickId < 0 && Math.hypot(x - sx, y - sy) < sr * 1.5f) stickId = id;
        }
        int up = a == MotionEvent.ACTION_UP || a == MotionEvent.ACTION_POINTER_UP ? id : -1;
        if (up >= 0 && up == stickId) stickId = -1;
        int m = 0;
        kx = sx; ky = sy;
        for (int i = 0; i < e.getPointerCount(); i++) {
            int pid = e.getPointerId(i);
            if (pid == up) continue;
            float x = e.getX(i), y = e.getY(i);
            if (pid == stickId) {
                float dx = (x - sx) / sr, dy = (y - sy) / sr, len = (float) Math.hypot(dx, dy);
                if (len > 1) { dx /= len; dy /= len; }
                kx = sx + dx * sr; ky = sy + dy * sr;
                m |= Bridge.dirs(dx, dy, .35f);
            } else for (Btn b : btns) if (hit(b, x, y)) m |= b.bit;
        }
        held = m;
        Bridge.touch(m);
        invalidate();
        return true;
    }

    private static boolean hit(Btn b, float x, float y) { return b != null && Math.hypot(x - b.x, y - b.y) < b.r * 1.2f; }

    void reset() { held = 0; stickId = -1; kx = sx; ky = sy; Bridge.touch(0); invalidate(); }
}
