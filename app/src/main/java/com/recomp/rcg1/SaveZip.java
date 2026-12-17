package com.recomp.rcg1;

import java.io.*;
import java.nio.file.Files;
import java.util.zip.*;

final class SaveZip {
    private static final long MAX = 64L << 20;

    static int export(File dir, OutputStream out) throws IOException {
        try (ZipOutputStream z = new ZipOutputStream(out)) { return add(dir, "", z); }
    }

    private static int add(File dir, String prefix, ZipOutputStream z) throws IOException {
        int n = 0;
        File[] fs = dir.listFiles();
        if (fs == null) return 0;
        for (File f : fs) {
            if (f.isDirectory()) { n += add(f, prefix + f.getName() + "/", z); continue; }
            z.putNextEntry(new ZipEntry(prefix + f.getName()));
            Files.copy(f.toPath(), z);
            z.closeEntry();
            n++;
        }
        return n;
    }

    /** Unpacks to a side folder first, so a bad zip never touches the current saves. The old saves stay in _savedata.bak. */
    static int restore(InputStream in, File dir) throws IOException {
        File tmp = new File(dir.getParentFile(), dir.getName() + ".new"), bak = new File(dir.getParentFile(), dir.getName() + ".bak");
        delete(tmp);
        if (!tmp.mkdirs()) throw new IOException("Cannot write to " + tmp.getParent());
        int n = 0;
        long total = 0;
        try (ZipInputStream z = new ZipInputStream(in)) {
            byte[] b = new byte[65536];
            for (ZipEntry e; (e = z.getNextEntry()) != null; ) {
                if (e.isDirectory()) continue;
                String name = e.getName().replace('\\', '/');
                int i = name.lastIndexOf("_savedata/");   // also accepts a zip of the PC save folder
                if (i >= 0) name = name.substring(i + 10);
                File f = new File(tmp, name);
                if (!f.getCanonicalPath().startsWith(tmp.getCanonicalPath() + File.separator)) throw new IOException("Unsafe path in zip");
                f.getParentFile().mkdirs();
                try (OutputStream o = new FileOutputStream(f)) {
                    for (int r; (r = z.read(b)) > 0; ) {
                        if ((total += r) > MAX) throw new IOException("Zip is too large to be a save");
                        o.write(b, 0, r);
                    }
                }
                n++;
            }
            if (n == 0) throw new IOException("No save files in this zip");
        } catch (IOException | RuntimeException e) { delete(tmp); throw e; }
        if (dir.exists()) {
            delete(bak);
            Files.move(dir.toPath(), bak.toPath());
        }
        Files.move(tmp.toPath(), dir.toPath());
        return n;
    }

    private static void delete(File f) {
        File[] k = f.listFiles();
        if (k != null) for (File c : k) delete(c);
        f.delete();
    }
}
