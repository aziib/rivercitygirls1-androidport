package com.recomp.rcg1;

import android.util.Log;
import java.io.BufferedOutputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.TreeMap;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.zip.CRC32;
import java.util.zip.CheckedInputStream;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/** Makes the OBB from a zip of the Windows game: packs the data, shrinks the sound and films, and checks every file it reads. */
final class Converter {
    interface Progress { void at(String what, double part); }

    private static final String TAG = "RcgConvert";
    private static final int BLOCK = 131072, ROOM = BLOCK + BLOCK / 255 + 16, BATCH = 64;
    private static final Pattern DATA = Pattern.compile("(globalgamemanagers|level|sharedassets|resources)(\\d*)((?:\\.assets)?(?:\\.resS|\\.resource)?)");
    private static final Pattern SYSTEM = Pattern.compile("(mscorlib|netstandard|System.*|Mono\\..*)\\.dll");
    private static native boolean squeeze(byte[] in, int n, byte[] out, int[] sizes);
    private static native String bank(String from, String to);

    private final File zip, obb, work;
    private final Progress progress;
    private volatile boolean stop;
    private long total, past;
    private int keptFilms;
    private final boolean fast = Recode.fast();
    boolean done;

    Converter(File z, File o, Progress p) { zip = z; obb = o; progress = p; work = new File(o.getParentFile(), "converting"); }
    void cancel() { stop = true; }

    /** Returns the message to show at the end. */
    String run() {
        long t = System.nanoTime();
        File part = new File(work, "obb");
        try {
            System.loadLibrary("rcgconv");
            clean();
            if (!work.mkdirs()) throw new IOException("Cannot write to " + work.getParent());
            double need = fast ? 3.5 : 4;   // films are kept at their PC size when the device cannot shrink them quickly
            if (work.getUsableSpace() < need * 1e9) throw new IOException("This needs about " + need + " GB of free space, and " + work.getUsableSpace() / 100000000 / 10.0 + " GB is free.");
            try (ZipFile z = new ZipFile(zip)) { convert(z, part); }
            Obb o = Obb.check(part);
            if (!o.ok()) throw new IOException(o.message);
            if (!part.renameTo(obb)) throw new IOException("Cannot save " + obb);
            done = true;
            long min = Math.max(1, Math.round((System.nanoTime() - t) / 6e10));
            Log.i(TAG, "done in " + (System.nanoTime() - t) / 1000000000 + " s, " + obb.length() + " bytes, films kept as they were: " + keptFilms);
            return "The game files are ready: " + obb.length() / 1000000 + " MB, made in " + min + " min. You can delete the zip now.";
        } catch (Throwable e) {
            if (stop) return "Cancelled. Nothing was changed.";
            Log.e(TAG, "failed", e);
            return e instanceof OutOfMemoryError ? "Not enough memory. Close other apps and try again." : e.getMessage() != null ? e.getMessage() : e.toString();
        } finally { clean(); }
    }

    private void clean() {
        File[] l = work.listFiles();
        if (l != null) for (File f : l) f.delete();
        work.delete();
    }

    private void convert(ZipFile z, File part) throws Exception {
        TreeMap<String, ZipEntry> all = new TreeMap<>();
        String root = null;
        for (ZipEntry e : Collections.list(z.entries())) {
            String n = e.getName().replace('\\', '/');
            if (e.isDirectory() || n.endsWith("/")) continue;
            all.put(n, e);
            if (n.endsWith("_Data/globalgamemanagers")) root = n.substring(0, n.length() - "globalgamemanagers".length());
        }
        if (root == null) throw new IOException(zip.getName() + " does not contain the Windows game (no _Data folder with the game data).");
        TreeMap<String, ZipEntry> in = new TreeMap<>();
        for (String n : all.tailMap(root).keySet()) if (n.startsWith(root)) in.put(n.substring(root.length()), all.get(n));

        List<String> data = new ArrayList<>(), rest = new ArrayList<>();
        for (String n : in.keySet()) {
            if (DATA.matcher(n).matches()) data.add(n);
            else if (n.startsWith("StreamingAssets/") && !n.startsWith("StreamingAssets/EOS/")) rest.add(n);
            else if (n.startsWith("Managed/") && n.endsWith(".dll") && !SYSTEM.matcher(n.substring(8)).matches()) rest.add(n);
        }
        data.sort((a, b) -> key(a).compareTo(key(b)));
        data.addAll(1, Arrays.asList("Resources/unity default resources", "Resources/unity_builtin_extra"));
        rest.add("RuntimeInitializeOnLoads.json");
        for (String n : new String[] { "Managed/Assembly-CSharp.dll", "StreamingAssets/Master Bank.bank", "RuntimeInitializeOnLoads.json", "Resources/unity default resources", "Resources/unity_builtin_extra" })
            if (!in.containsKey(n)) throw new IOException("The zip is missing " + n);
        for (String n : data) total += in.get(n).getSize();
        for (String n : rest) total += weight(n, in.get(n).getSize());

        try (ZipOutputStream out = new ZipOutputStream(new BufferedOutputStream(new FileOutputStream(part), 1 << 20))) {
            out.setLevel(9);
            out.putNextEntry(new ZipEntry("assets/rcg1.json"));
            out.write(("{\"format\": " + Obb.FORMAT + ", \"game\": \"rcg1\", \"unity\": \"2021.3.20f1\", \"files\": " + (rest.size() + 1) + ", \"built\": \"on device\"}").getBytes("UTF-8"));
            out.closeEntry();
            bundle(z, in, data, out);
            int films = 0, film = 0;
            for (String n : rest) if (n.endsWith(".mp4")) films++;
            byte[] buf = new byte[1 << 20];
            for (String n : rest) {
                ZipEntry e = in.get(n);
                String to = "assets/" + (n.startsWith("StreamingAssets/") ? n.substring(16) : n.startsWith("Managed/") ? n : "Managed/" + n);
                boolean bank = n.endsWith(".bank"), movie = n.endsWith(".mp4");
                long w = weight(n, e.getSize());
                if (!bank && !movie) {
                    tell("Copying the game code", 0);
                    out.putNextEntry(new ZipEntry(to));
                    try (Source s = new Source(z, e)) { for (int k; (k = s.read(buf)) > 0; ) out.write(buf, 0, k); }
                    out.closeEntry();
                } else {
                    String what = bank ? "Converting sound: " + new File(n).getName() : (fast ? "Converting film " : "Copying film ") + ++film + " of " + films;
                    File src = new File(work, "in"), dst = new File(work, "out");
                    tell(what, 0);
                    try (Source s = new Source(z, e); OutputStream o = new FileOutputStream(src)) { for (int k; (k = s.read(buf)) > 0; ) o.write(buf, 0, k); }
                    if (bank) {
                        String err = bank(src.getPath(), dst.getPath());
                        if (err != null) throw new IOException(new File(n).getName() + ": " + err);
                    } else if (!fast || !Recode.film(src, dst, part1 -> { tell(what, (long) (w * part1)); })) { keptFilms++; dst = src; }
                    store(out, to, dst);
                    src.delete();
                    new File(work, "out").delete();
                }
                past += w;
            }
        }
    }

    private long weight(String n, long size) { return n.endsWith(".mp4") && fast ? size * 3 : size; }

    /** The order in which Unity lists the files. */
    private static String key(String n) {
        Matcher m = DATA.matcher(n);
        m.matches();
        int kind = Arrays.asList("globalgamemanagers", "level", "sharedassets", "resources").indexOf(m.group(1));
        return kind + String.format("%06d", m.group(2).isEmpty() ? 0 : Integer.parseInt(m.group(2))) + m.group(3);
    }

    private void tell(String what, long extra) throws IOException {
        if (stop) throw new IOException("cancelled");
        progress.at(what + "\n" + Math.min(99, 100 * (past + extra) / total) + " %", (double) (past + extra) / total);
    }

    /** Reads a file of the zip and fails at its end if it does not match its checksum. */
    private final class Source extends CheckedInputStream {
        private final ZipEntry e;
        private long n;
        Source(ZipFile z, ZipEntry e) throws IOException { super(z.getInputStream(e), new CRC32()); this.e = e; }
        @Override public int read(byte[] b, int o, int l) throws IOException {
            if (stop) throw new IOException("cancelled");
            int k;
            try { k = super.read(b, o, l); } catch (java.util.zip.ZipException x) { throw new IOException("The zip is damaged at " + e.getName()); }
            if (k > 0) n += k;
            else if (n != e.getSize() || getChecksum().getValue() != e.getCrc()) throw new IOException("The zip is damaged at " + e.getName());
            return k;
        }
    }

    private static void store(ZipOutputStream out, String name, File f) throws IOException {
        byte[] b = new byte[1 << 20];
        CRC32 c = new CRC32();
        try (InputStream s = new FileInputStream(f)) { for (int k; (k = s.read(b)) > 0; ) c.update(b, 0, k); }
        ZipEntry e = new ZipEntry(name);
        e.setMethod(ZipEntry.STORED);
        e.setSize(f.length());
        e.setCompressedSize(f.length());
        e.setCrc(c.getValue());
        out.putNextEntry(e);
        try (InputStream s = new FileInputStream(f)) { for (int k; (k = s.read(b)) > 0; ) out.write(b, 0, k); }
        out.closeEntry();
    }

    /** Packs the data files into one data.unity3d in LZ4 blocks, which can be read in place. */
    private void bundle(ZipFile z, TreeMap<String, ZipEntry> in, List<String> files, ZipOutputStream out) throws Exception {
        File blocks = new File(work, "blocks"), whole = new File(work, "data");
        ByteArrayOutputStream table = new ByteArrayOutputStream(), list = new ByteArrayOutputStream();
        DataOutputStream t = new DataOutputStream(table), l = new DataOutputStream(list);
        byte[] raw = new byte[BLOCK * BATCH], packed = new byte[ROOM * BATCH];
        int[] sizes = new int[BATCH];
        int have = 0, count = 0;
        long pos = 0, size = 0;
        try (OutputStream o = new FileOutputStream(blocks)) {
            for (int i = 0; i <= files.size(); i++) {
                boolean end = i == files.size();
                Source s = end ? null : new Source(z, in.get(files.get(i)));
                for (int k = 0; end || (k = s.read(raw, have, raw.length - have)) > 0; ) {
                    have += k;
                    if (have < raw.length && !end) continue;
                    if (have > 0 && !squeeze(raw, have, packed, sizes)) throw new IOException("The data could not be packed. Try again.");
                    for (int b = 0; b * BLOCK < have; b++) {
                        int n = Math.min(BLOCK, have - b * BLOCK);
                        o.write(packed, b * ROOM, sizes[b]);
                        t.writeInt(n); t.writeInt(sizes[b]); t.writeShort(sizes[b] < n ? 3 : 0);
                        size += sizes[b];
                        count++;
                    }
                    past += have;
                    tell("Packing the game data", 0);
                    have = 0;
                    if (end) break;
                }
                if (end) break;
                s.close();
                String n = files.get(i);
                long len = in.get(n).getSize();
                l.writeLong(pos); l.writeLong(len); l.writeInt(n.endsWith(".resS") || n.endsWith(".resource") ? 0 : 4);
                l.write(n.getBytes("UTF-8")); l.write(0);
                pos += len;
            }
        }
        ByteArrayOutputStream m = new ByteArrayOutputStream();
        DataOutputStream d = new DataOutputStream(m);
        d.write(new byte[16]); d.writeInt(count); d.write(table.toByteArray()); d.writeInt(files.size()); d.write(list.toByteArray());
        byte[] meta = m.toByteArray();
        ByteArrayOutputStream h = new ByteArrayOutputStream();
        d = new DataOutputStream(h);
        d.writeBytes("UnityFS\0"); d.writeInt(7); d.writeBytes("5.x.x\0"); d.writeBytes("2021.3.20f1\0");
        int start = h.size() + 20 + 15 & ~15, body = start + meta.length + 15 & ~15;
        d.writeLong(body + size); d.writeInt(meta.length); d.writeInt(meta.length); d.writeInt(0x240);   // the list itself is not compressed
        try (OutputStream o = new BufferedOutputStream(new FileOutputStream(whole)); InputStream b = new FileInputStream(blocks)) {
            o.write(Arrays.copyOf(h.toByteArray(), start));
            o.write(Arrays.copyOf(meta, body - start));
            for (int k; (k = b.read(raw)) > 0; ) o.write(raw, 0, k);
        }
        blocks.delete();
        store(out, "assets/bin/Data/data.unity3d", whole);
        whole.delete();
    }
}
