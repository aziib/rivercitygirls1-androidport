package com.recomp.rcg1;

import android.content.Context;
import android.net.Uri;
import android.os.Environment;
import android.os.ParcelFileDescriptor;
import android.provider.DocumentsContract;
import android.system.Os;
import java.io.File;
import java.io.InputStream;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import org.json.JSONObject;

/** Finds and checks the OBB that holds the game data. */
final class Obb {
    static final String NAME = "main.1.com.recomp.rcg1.obb";
    static final int FORMAT = 2;
    final File file;
    final String message;
    private Obb(File f, String m) { file = f; message = m; }
    boolean ok() { return file != null; }

    /** Looks at the remembered file first, then in the standard OBB folder. */
    static Obb find(Context c, Prefs p) {
        File dir = c.getObbDir();   // also creates the folder, ready for a manual copy
        String problem = null;
        if (!p.obb().isEmpty()) {
            Obb o = check(new File(p.obb()));
            if (o.ok()) return o;
            problem = o.message;
        }
        File[] files = dir == null ? null : dir.listFiles((d, n) -> n.startsWith("main.") && n.endsWith(".obb"));
        if (files != null) for (File f : files) {
            Obb o = check(f);
            if (o.ok()) return o;
            problem = o.message;
        }
        return new Obb(null, (problem != null ? problem + "\n" : "Not installed. ") + "Copy " + NAME + " to " + dir + " and press Refresh, or locate it.");
    }

    static Obb check(File f) {
        if (!f.isFile()) return new Obb(null, "No longer at " + f);
        if (!f.canRead()) return new Obb(null, "Cannot read " + f + ". Use Locate and allow file access.");
        // The zip index is at the end of the file, so an interrupted copy fails to open here.
        try (ZipFile z = new ZipFile(f)) {
            ZipEntry e = z.getEntry("assets/rcg1.json");
            if (e == null) return new Obb(null, f.getName() + " is not the River City Girls OBB");
            JSONObject j;
            try (InputStream in = z.getInputStream(e)) { j = new JSONObject(new String(in.readAllBytes(), "UTF-8")); }
            if (j.getInt("format") != FORMAT) return new Obb(null, f.getName() + " was made for another version of this app. Copy the newer OBB.");
            if (z.getEntry("assets/bin/Data/data.unity3d") == null || z.size() != j.getInt("files") + 1)
                return new Obb(null, f.getName() + " has missing files");
            return new Obb(f, "Installed, " + f.length() / 1000000 + " MB\n" + f);
        } catch (Exception ex) {
            return new Obb(null, f.getName() + " is incomplete or damaged.");
        }
    }

    /** Real path of a picked folder or file, or null when it has none (cloud storage). */
    static File toPath(Context c, Uri u, boolean tree) {
        if ("com.android.externalstorage.documents".equals(u.getAuthority())) {
            String[] p = (tree ? DocumentsContract.getTreeDocumentId(u) : DocumentsContract.getDocumentId(u)).split(":", 2);
            File root = "primary".equals(p[0]) ? Environment.getExternalStorageDirectory() : new File("/storage/" + p[0]);
            return p.length < 2 || p[1].isEmpty() ? root : new File(root, p[1]);
        }
        if (tree) return null;
        // Other pickers, such as Downloads, hide the path, but the opened file still shows it.
        try (ParcelFileDescriptor fd = c.getContentResolver().openFileDescriptor(u, "r")) {
            File f = new File(Os.readlink("/proc/self/fd/" + fd.getFd()));
            return f.isFile() ? f : null;
        } catch (Exception e) { return null; }
    }
}
