package com.recomp.rcg1;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.Settings;
import android.view.KeyEvent;
import android.view.WindowManager;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.io.File;
import java.io.InputStream;
import java.io.OutputStream;

/** Startup screen: game files, saves, settings and cheats. */
public final class MainActivity extends Activity {
    private static final int OBB = 1, SAVES = 2, EXPORT = 3, IMPORT = 4, ZIP = 5;
    private Prefs prefs;
    private TextView obbRow, saveRow;
    private AlertDialog ask;
    private boolean asked;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        prefs = new Prefs(this);
        LinearLayout root = new LinearLayout(this);
        Ui left = column(root), right = column(root);

        TextView title = left.text("River City Girls", 26, 0xFFFF6FAE);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        left.box.addView(title);
        left.note("Version 0.1");
        left.button("Play", Ui.PINK, this::play);
        left.header("Game files (OBB)");
        obbRow = left.note("");
        left.button("Refresh", Ui.PANEL, () -> { if (refresh()) toast("Game files found"); else askForObb(); });
        left.button("Locate OBB file", Ui.PANEL, () -> pick(OBB));
        left.button("Make OBB from PC game zip", Ui.PANEL, () -> pick(ZIP));
        left.header("Saves");
        left.button("Choose save folder", Ui.PANEL, () -> pick(SAVES));
        saveRow = left.note("");
        left.button("Export saves as zip", Ui.PANEL, () -> open(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                .addCategory(Intent.CATEGORY_OPENABLE).setType("application/zip").putExtra(Intent.EXTRA_TITLE, "rcg1-saves.zip"), EXPORT));
        left.button("Import saves from zip", Ui.PANEL, () -> open(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                .addCategory(Intent.CATEGORY_OPENABLE).setType("application/zip"), IMPORT));

        right.header("Settings");
        right.settings(prefs, () -> { });
        right.header("Cheats");
        right.cheats(prefs, false, () -> { });
        setContentView(root);
    }

    private Ui column(LinearLayout root) {
        ScrollView s = new ScrollView(this);
        LinearLayout l = new LinearLayout(this);
        l.setOrientation(LinearLayout.VERTICAL);
        Ui ui = new Ui(this, l);
        l.setPadding(ui.dp(20), ui.dp(16), ui.dp(20), ui.dp(16));
        s.addView(l);
        root.addView(s, new LinearLayout.LayoutParams(0, -1, 1));
        return ui;
    }

    private void pick(int code) {
        if (Build.VERSION.SDK_INT >= 30 && !Environment.isExternalStorageManager()) {
            toast("Allow file access, then go back and try again");
            startActivity(new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:" + getPackageName())));
            return;
        }
        open(code != SAVES ? new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*")
                : new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE), code);
    }

    private void open(Intent i, int code) {
        try { startActivityForResult(i, code); }
        catch (ActivityNotFoundException e) { toast("This device has no file picker"); }
    }

    @Override public boolean dispatchKeyEvent(KeyEvent e) { return super.dispatchKeyEvent(Bridge.menuKey(e, prefs.swaps())); }
    @Override protected void onResume() { super.onResume(); Ui.immersive(this); if (!refresh() && !asked) { asked = true; askForObb(); } }
    @Override public void onWindowFocusChanged(boolean f) { super.onWindowFocusChanged(f); if (f) Ui.immersive(this); }

    /** Looks for the OBB again and returns whether it is ready. */
    private boolean refresh() {
        Obb o = Obb.find(this, prefs);
        status(obbRow, o.ok(), o.message);
        if (o.ok()) prefs.set("obb", o.file.getPath());
        if (o.ok() && ask != null) { ask.dismiss(); ask = null; }
        File s = prefs.saveDir();
        s.mkdirs();
        status(saveRow, s.isDirectory() && s.canWrite(), s.getPath());
        return o.ok();
    }

    private void askForObb() {
        if (ask != null && ask.isShowing()) return;
        ask = new AlertDialog.Builder(this).setTitle("Game files not found").setMessage(Obb.find(this, prefs).message)
                .setPositiveButton("Locate", (d, w) -> pick(OBB))
                .setNeutralButton("Refresh", (d, w) -> { if (!refresh()) obbRow.post(this::askForObb); })
                .setNegativeButton("Use PC game zip", (d, w) -> pick(ZIP)).show();
    }

    private static void status(TextView v, boolean ok, String msg) {
        v.setText((ok ? "✔ " : "✘ ") + msg);
        v.setTextColor(ok ? 0xFF7BE495 : 0xFFFF8A8A);
    }

    private void play() {
        if (!refresh()) { askForObb(); return; }
        startActivity(new Intent(this, GameActivity.class));
        finish();   // settings can change in the game, so this page is made again afterwards
    }

    @Override protected void onActivityResult(int code, int result, Intent d) {
        if (result != RESULT_OK || d == null || d.getData() == null) return;
        Uri u = d.getData();
        if (code == OBB || code == SAVES || code == ZIP) {
            File f = Obb.toPath(this, u, code == SAVES);
            if (f == null) toast("Pick something stored on this device or its SD card");
            else if (code == ZIP) convert(f);
            else if (code == SAVES) prefs.set("saveDir", f.getPath());
            else {
                Obb o = Obb.check(f);
                if (o.ok()) prefs.set("obb", f.getPath()); else toast(o.message);
            }
            refresh();
            return;
        }
        File saves = prefs.saveDir();
        new Thread(() -> {
            String msg;
            try {
                if (code == EXPORT) {
                    try (OutputStream o = getContentResolver().openOutputStream(u)) { msg = "Exported " + SaveZip.export(saves, o) + " save files"; }
                } else {
                    try (InputStream i = getContentResolver().openInputStream(u)) { msg = "Imported " + SaveZip.restore(i, saves) + " save files"; }
                }
            } catch (Exception e) { msg = "Failed: " + e.getMessage(); }
            String m = msg;
            runOnUiThread(() -> toast(m));
        }).start();
    }

    /** Turns the PC game zip into the OBB, with a progress window. */
    private void convert(File zip) {
        if (ask != null) { ask.dismiss(); ask = null; }
        asked = true;
        Ui ui = new Ui(this, new LinearLayout(this));
        ui.box.setOrientation(LinearLayout.VERTICAL);
        ui.box.setPadding(ui.dp(24), ui.dp(12), ui.dp(24), 0);
        TextView text = ui.note("Opening " + zip.getName());
        ProgressBar bar = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        bar.setMax(1000);
        ui.box.addView(bar);
        ui.note("This is needed once. Keep this screen open until it is done.");
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        Converter c = new Converter(zip, new File(getObbDir(), Obb.NAME), (what, part) -> runOnUiThread(() -> { text.setText(what); bar.setProgress((int) (part * 1000)); }));
        AlertDialog d = new AlertDialog.Builder(this).setTitle("Preparing the game files").setView(ui.box).setCancelable(false)
                .setNegativeButton("Cancel", (x, w) -> c.cancel()).show();
        new Thread(() -> {
            String msg = c.run();
            runOnUiThread(() -> {
                if (isDestroyed()) return;
                getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                d.dismiss();
                if (c.done) prefs.set("obb", "");   // use the new file rather than an older remembered one
                refresh();
                new AlertDialog.Builder(this).setTitle(c.done ? "Ready to play" : "Not finished").setMessage(msg).setPositiveButton("OK", null).show();
            });
        }, "converter").start();
    }

    private void toast(String s) { Toast.makeText(this, s, Toast.LENGTH_LONG).show(); }
}
