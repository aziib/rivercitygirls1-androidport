using System; using UnityEngine; using UnityEngine.Video;
namespace Rcg
{
    /// <summary>What a platform must offer to show a film. Without one, films end at once.</summary>
    public interface IFilm : IDisposable { int Width { get; } int Height { get; } double Length { get; } bool Ready { get; } bool Ended { get; } double Time { get; } void Play(); void Pause(); void Volume(float v); /** The picture of now, or null before the first one. */ NTex Frame(); }
    public sealed class NVideo : NComponent
    {
        public static Func<string, IFilm> Open;
        public VideoSource source; public string url = ""; public VideoRenderMode mode; public Camera camera; public RenderTexture target; public Renderer renderer; public string prop = ""; public bool loop, waitFirst, awake, skip = true, prepared, playing, paused, frames; public float alpha = 1, speed = 1; public VideoAspectRatio aspect = VideoAspectRatio.FitInside; public VideoAudioOutputMode audio; public ushort tracks; public AudioSource sound;
        public IFilm film; public bool tried; double start;
        public override void Added() => All<NVideo>.Add(this); public override void Removed() { Close(); All<NVideo>.Remove(this); }
        public void Close() { film?.Dispose(); film = null; now = null; tried = prepared = playing = paused = false; }
        public void Prepare() { if (tried) return; tried = true; try { film = Open?.Invoke(url); } catch (Exception e) { Log.Error("film " + url, e); } if (film == null) Log.Info("[film] no player for " + url); }
        public void Play() { Prepare(); if (!paused) start = Player.Unscaled; playing = true; paused = false; if (prepared) film?.Play(); }
        public void Pause() { if (!playing) return; playing = false; paused = true; film?.Pause(); }
        public double Time => film?.Time ?? (playing ? Player.Unscaled - start : 0);
        /// <summary>Shows the films that play in front of a camera.</summary>
        public static void Near(NCam c) { foreach (var v in All<NVideo>.L) if (v.film != null && v.prepared && v.mode is VideoRenderMode.CameraNearPlane or VideoRenderMode.CameraFarPlane && Table.Alive(v.camera) && ReferenceEquals(v.camera, c.obj) && v.now != null) { float a = (float)v.now.w / v.now.h * c.Pixel.height / c.Pixel.width, x = 1, y = 1; if (v.aspect == VideoAspectRatio.FitInside) { if (a > 1) y = 1 / a; else x = a; } Draw.Film(v.now, x, y); } }
        NTex now; public static void Hold(bool on) { foreach (var v in All<NVideo>.L) if (v.playing && v.prepared) { if (on) v.film?.Pause(); else v.film?.Play(); } }
        public static void Frame()
        {
            foreach (var v in All<NVideo>.L.ToArray())
            {
                if (!v.tried || v.destroyed) continue; var p = (VideoPlayer)v.obj;
                if (!v.prepared) { if (v.film != null && !v.film.Ready) continue; v.prepared = true; if (v.playing) v.film?.Play(); VideoPlayer.InvokePrepareCompletedCallback_Internal(p); if (v.destroyed) continue; }
                if (v.film != null && (v.now = v.film.Frame()) != null) { if (v.mode == VideoRenderMode.MaterialOverride && v.renderer != null && Table.Get<NRend>(v.renderer) is { } r) { r.mpb ??= new Props(); r.mpb.Set(Ids.Of(string.IsNullOrEmpty(v.prop) ? "_MainTex" : v.prop), (UnityEngine.Object)v.now.obj); } else if (v.mode == VideoRenderMode.RenderTexture && Table.Alive(v.target)) Draw.Blit(v.now, NTex.Of(v.target), null, -1, Vector2.one, Vector2.zero); }
                if (!v.playing) continue; if (v.sound != null && Table.Alive(v.sound)) v.film?.Volume(v.sound.mute ? 0 : v.sound.volume); if (!(v.film?.Ended ?? Player.Unscaled - v.start > .25)) continue;
                if (v.loop && v.film != null) { var u = v.url; v.Close(); v.url = u; v.Play(); } else v.playing = false; VideoPlayer.InvokeLoopPointReachedCallback_Internal(p);
            }
        }
    }
    [For("UnityEngine.Video.VideoPlayer")] public static class VideoCalls
    {
        static NVideo N(VideoPlayer v) => Table.Get<NVideo>(v);
        public static VideoSource get_source(VideoPlayer v) => N(v).source; public static void set_source(VideoPlayer v, VideoSource value) => N(v).source = value;
        public static string get_url(VideoPlayer v) => N(v).url; public static void set_url(VideoPlayer v, string value) { var n = N(v); if (n.url == value) return; n.Close(); n.url = value ?? ""; }
        public static VideoRenderMode get_renderMode(VideoPlayer v) => N(v).mode; public static void set_renderMode(VideoPlayer v, VideoRenderMode value) => N(v).mode = value;
        public static Camera get_targetCamera(VideoPlayer v) => N(v).camera; public static void set_targetCamera(VideoPlayer v, Camera value) => N(v).camera = value;
        public static RenderTexture get_targetTexture(VideoPlayer v) => N(v).target; public static void set_targetTexture(VideoPlayer v, RenderTexture value) => N(v).target = value;
        public static Renderer get_targetMaterialRenderer(VideoPlayer v) => N(v).renderer; public static void set_targetMaterialRenderer(VideoPlayer v, Renderer value) => N(v).renderer = value;
        public static string get_targetMaterialProperty(VideoPlayer v) => N(v).prop; public static void set_targetMaterialProperty(VideoPlayer v, string value) => N(v).prop = value;
        public static VideoAspectRatio get_aspectRatio(VideoPlayer v) => N(v).aspect; public static void set_aspectRatio(VideoPlayer v, VideoAspectRatio value) => N(v).aspect = value;
        public static float get_targetCameraAlpha(VideoPlayer v) => N(v).alpha; public static void set_targetCameraAlpha(VideoPlayer v, float value) => N(v).alpha = value;
        public static void Prepare(VideoPlayer v) => N(v).Prepare(); public static bool get_isPrepared(VideoPlayer v) => N(v).prepared;
        public static void Play(VideoPlayer v) => N(v).Play(); public static void Pause(VideoPlayer v) => N(v).Pause(); public static void Stop(VideoPlayer v) => N(v).Close();
        public static bool get_isPlaying(VideoPlayer v) => N(v).playing; public static bool get_isPaused(VideoPlayer v) => N(v).paused;
        public static bool get_playOnAwake(VideoPlayer v) => N(v).awake; public static void set_playOnAwake(VideoPlayer v, bool value) => N(v).awake = value;
        public static bool get_waitForFirstFrame(VideoPlayer v) => N(v).waitFirst; public static void set_waitForFirstFrame(VideoPlayer v, bool value) => N(v).waitFirst = value;
        public static bool get_isLooping(VideoPlayer v) => N(v).loop; public static void set_isLooping(VideoPlayer v, bool value) => N(v).loop = value;
        public static float get_playbackSpeed(VideoPlayer v) => N(v).speed; public static void set_playbackSpeed(VideoPlayer v, float value) => N(v).speed = value;
        public static double get_time(VideoPlayer v) => N(v).Time; public static double get_length(VideoPlayer v) => N(v).film?.Length ?? .25;
        public static uint get_width(VideoPlayer v) => (uint)(N(v).film?.Width ?? 1280); public static uint get_height(VideoPlayer v) => (uint)(N(v).film?.Height ?? 720);
        public static ushort get_controlledAudioTrackMaxCount() => 64; public static ushort get_audioTrackCount(VideoPlayer v) => 1;
        public static ushort GetControlledAudioTrackCount(VideoPlayer v) => N(v).tracks; public static void SetControlledAudioTrackCount(VideoPlayer v, ushort value) => N(v).tracks = value;
        public static void EnableAudioTrack(VideoPlayer v, ushort trackIndex, bool enabled) { } public static bool IsAudioTrackEnabled(VideoPlayer v, ushort trackIndex) => true;
        public static VideoAudioOutputMode get_audioOutputMode(VideoPlayer v) => N(v).audio; public static void set_audioOutputMode(VideoPlayer v, VideoAudioOutputMode value) => N(v).audio = value;
        public static AudioSource GetTargetAudioSource(VideoPlayer v, ushort trackIndex) => N(v).sound; public static void SetTargetAudioSource(VideoPlayer v, ushort trackIndex, AudioSource source) => N(v).sound = source;
    }
    public sealed class NAudio : NComponent { public float volume = 1, pitch = 1, time; public bool loop, mute, playing; public AudioClip clip; }
    [For("UnityEngine.AudioSource")] public static class AudioSourceCalls
    {
        static NAudio N(AudioSource a) => Table.Get<NAudio>(a);
        public static float get_volume(AudioSource a) => N(a).volume; public static void set_volume(AudioSource a, float value) => N(a).volume = Math.Clamp(value, 0, 1);
        public static float GetPitch(AudioSource source) => N(source).pitch; public static void SetPitch(AudioSource source, float pitch) => N(source).pitch = pitch;
        public static bool get_mute(AudioSource a) => N(a).mute; public static void set_mute(AudioSource a, bool value) => N(a).mute = value;
        public static bool get_loop(AudioSource a) => N(a).loop; public static void set_loop(AudioSource a, bool value) => N(a).loop = value;
        public static AudioClip get_clip(AudioSource a) => N(a).clip; public static void set_clip(AudioSource a, AudioClip value) => N(a).clip = value;
    }
}
