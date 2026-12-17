package com.recomp.rcg1;

import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaCodecList;
import android.media.MediaExtractor;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.util.Log;
import android.view.Surface;
import java.io.File;
import java.io.IOException;
import java.nio.ByteBuffer;

/** Makes a film smaller with the device's own video encoder. The picture size, frame times and sound stay the same. */
final class Recode {
    interface Part { void at(double p) throws IOException; }

    /** Whether the device can encode video in hardware. Without it, the films would take many hours. */
    static boolean fast() {
        for (MediaCodecInfo i : new MediaCodecList(MediaCodecList.REGULAR_CODECS).getCodecInfos())
            if (i.isEncoder() && i.isHardwareAccelerated()) for (String t : i.getSupportedTypes()) if (t.equalsIgnoreCase(MediaFormat.MIMETYPE_VIDEO_HEVC)) return true;
        return false;
    }

    /** Returns false if the film is better left as it is. Only a cancel throws. */
    static boolean film(File from, File to, Part progress) throws IOException {
        IOException[] stopped = new IOException[1];
        try {
            long t = System.nanoTime();
            int[] frames = run(from, to, p -> { try { progress.at(p); } catch (IOException e) { stopped[0] = e; throw e; } });
            Log.i("RcgConvert", "film " + frames[0] + " frames in, " + frames[1] + " out, " + from.length() + " -> " + to.length() + " bytes, " + (System.nanoTime() - t) / 1000000 + " ms");
            return frames[0] == frames[1] && to.length() < from.length() * 9 / 10;
        } catch (Exception e) {
            if (stopped[0] != null) throw stopped[0];
            Log.w("RcgConvert", "film left as it is", e);
            return false;
        }
    }

    private static int[] run(File from, File to, Part progress) throws Exception {
        MediaExtractor video = new MediaExtractor(), audio = new MediaExtractor();
        MediaCodec dec = null, enc = null;
        MediaMuxer mux = null;
        Surface surface = null;
        int in = 0, out = 0;
        try {
            video.setDataSource(from.getPath());
            audio.setDataSource(from.getPath());
            MediaFormat vf = select(video, "video/"), af = select(audio, "audio/");
            if (vf == null) throw new IOException("no picture");
            int w = vf.getInteger(MediaFormat.KEY_WIDTH), h = vf.getInteger(MediaFormat.KEY_HEIGHT);
            int fps = vf.containsKey(MediaFormat.KEY_FRAME_RATE) ? vf.getInteger(MediaFormat.KEY_FRAME_RATE) : 30;
            long length = Math.max(1, vf.getLong(MediaFormat.KEY_DURATION));
            double source = from.length() * 8e6 / length;   // bits per second
            MediaFormat f = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_HEVC, w, h);
            f.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
            f.setInteger(MediaFormat.KEY_BIT_RATE, (int) Math.min(source * .45, w * (double) h * 2.9));   // 6 Mbit/s at 1080p
            f.setInteger(MediaFormat.KEY_FRAME_RATE, Math.max(1, fps));
            f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 2);
            for (String k : new String[] { MediaFormat.KEY_COLOR_STANDARD, MediaFormat.KEY_COLOR_RANGE, MediaFormat.KEY_COLOR_TRANSFER }) if (vf.containsKey(k)) f.setInteger(k, vf.getInteger(k));
            enc = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_HEVC);
            enc.configure(f, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            surface = enc.createInputSurface();
            enc.start();
            dec = MediaCodec.createDecoderByType(vf.getString(MediaFormat.KEY_MIME));
            vf.setInteger("allow-frame-drop", 0);
            dec.configure(vf, surface, null, 0);
            dec.start();
            mux = new MediaMuxer(to.getPath(), MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);

            MediaCodec.BufferInfo b = new MediaCodec.BufferInfo();
            boolean read = false, decoded = false;
            int vt = -1, at = -1;
            long last = System.nanoTime(), seen = 0;
            for (boolean end = false; !end; ) {
                boolean moved = false;
                if (!read) {
                    int i = dec.dequeueInputBuffer(0);
                    if (i >= 0) {
                        int n = video.readSampleData(dec.getInputBuffer(i), 0);
                        read = n < 0;
                        if (read) dec.queueInputBuffer(i, 0, 0, 0, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
                        else { dec.queueInputBuffer(i, 0, n, video.getSampleTime(), 0); video.advance(); in++; }
                        moved = true;
                    }
                }
                if (!decoded) {
                    int i = dec.dequeueOutputBuffer(b, 0);
                    if (i >= 0) {
                        dec.releaseOutputBuffer(i, b.size > 0);
                        if ((b.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) { decoded = true; enc.signalEndOfInputStream(); }
                        moved = true;
                    }
                }
                int i = enc.dequeueOutputBuffer(b, moved ? 0 : 5000);
                if (i == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                    vt = mux.addTrack(enc.getOutputFormat());
                    if (af != null) at = mux.addTrack(af);
                    mux.start();
                } else if (i >= 0) {
                    ByteBuffer d = enc.getOutputBuffer(i);
                    if (b.size > 0 && (b.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                        mux.writeSampleData(vt, d, b);
                        seen = Math.max(seen, b.presentationTimeUs);
                        if (++out % 30 == 0) progress.at(Math.min(1, seen / (double) length));
                    }
                    end = (b.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0;
                    enc.releaseOutputBuffer(i, false);
                    moved = true;
                }
                if (moved) last = System.nanoTime();
                else { progress.at(Math.min(1, seen / (double) length)); if (System.nanoTime() - last > 20e9) throw new IOException("the video hardware stopped"); }
            }
            if (af != null) {
                ByteBuffer d = ByteBuffer.allocate(1 << 20);
                for (int n; (n = audio.readSampleData(d, 0)) >= 0; audio.advance()) { b.set(0, n, audio.getSampleTime(), MediaCodec.BUFFER_FLAG_KEY_FRAME); mux.writeSampleData(at, d, b); }
            }
            mux.stop();
        } finally {
            if (dec != null) dec.release();
            if (enc != null) enc.release();
            if (surface != null) surface.release();
            if (mux != null) try { mux.release(); } catch (Exception e) { /* never started */ }
            video.release();
            audio.release();
        }
        return new int[] { in, out };
    }

    private static MediaFormat select(MediaExtractor x, String kind) {
        for (int i = 0; i < x.getTrackCount(); i++) if (x.getTrackFormat(i).getString(MediaFormat.KEY_MIME).startsWith(kind)) { x.selectTrack(i); return x.getTrackFormat(i); }
        return null;
    }
}
