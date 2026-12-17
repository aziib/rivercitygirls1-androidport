using System; using System.Collections.Generic; using System.Text; using FMOD; using FMOD.Studio; using FSystem = FMOD.Studio.System;
namespace Rcg
{
    [For("FMOD.Studio.System")] public static class StudioCalls
    {
        static readonly IntPtr sys = Audio.New(new Audio.Obj()), core = Audio.New(new Audio.Obj()); static readonly Dictionary<string, float> par = new(StringComparer.OrdinalIgnoreCase);
        static RESULT Give(Audio.Obj o, ref IntPtr r) { r = o?.handle ?? IntPtr.Zero; return o == null ? RESULT.ERR_EVENT_NOTFOUND : RESULT.OK; }
        public static RESULT FMOD_Studio_System_Create(ref IntPtr system, uint headerversion) { system = sys; return RESULT.OK; }
        public static bool FMOD_Studio_System_IsValid(IntPtr system) => system == sys;
        public static RESULT FMOD_Studio_System_GetCoreSystem(IntPtr system, ref IntPtr coresystem) { coresystem = core; return RESULT.OK; }
        public static RESULT FMOD_Studio_System_Update(IntPtr system) { Audio.Update(); return RESULT.OK; }
        public static RESULT FMOD_Studio_System_GetEvent(IntPtr system, byte[] path, ref IntPtr _event) => Give(Audio.Path(Audio.Text(path)), ref _event);
        public static RESULT FMOD_Studio_System_GetBus(IntPtr system, byte[] path, ref IntPtr bus) => Give(Audio.Path(Audio.Text(path)), ref bus);
        public static RESULT FMOD_Studio_System_GetVCA(IntPtr system, byte[] path, ref IntPtr vca) => Give(Audio.Path(Audio.Text(path)), ref vca);
        public static RESULT FMOD_Studio_System_GetBank(IntPtr system, byte[] path, ref IntPtr bank) => Give(Audio.Path(Audio.Text(path)), ref bank);
        public static RESULT FMOD_Studio_System_GetEventByID(IntPtr system, ref GUID id, ref IntPtr _event) => Give(Audio.ById(Audio.Of(id)), ref _event);
        public static RESULT FMOD_Studio_System_GetBusByID(IntPtr system, ref GUID id, ref IntPtr bus) => Give(Audio.ById(Audio.Of(id)), ref bus);
        public static RESULT FMOD_Studio_System_LookupID(IntPtr system, byte[] path, ref GUID id) { var o = Audio.Path(Audio.Text(path)); if (o == null) return RESULT.ERR_EVENT_NOTFOUND; id = o.id; return RESULT.OK; }
        public static RESULT FMOD_Studio_System_LookupPath(IntPtr system, ref GUID id, IntPtr path, int size, ref int retrieved) => Audio.Copy(Audio.ById(Audio.Of(id))?.path ?? "", path, size, ref retrieved);
        public static RESULT FMOD_Studio_System_LoadBankFile(IntPtr system, byte[] filename, LOAD_BANK_FLAGS flags, ref IntPtr bank) => Audio.Load(Audio.Text(filename)) is { } o ? Give(o, ref bank) : RESULT.ERR_FILE_NOTFOUND;
        public static RESULT FMOD_Studio_System_SetParameterByName(IntPtr system, byte[] name, float value, bool ignoreseekspeed) { par[Audio.Text(name)] = value; Audio.SetAll(Audio.Text(name), value); return RESULT.OK; }
        public static RESULT FMOD_Studio_System_GetParameterByName(IntPtr system, byte[] name, ref float value, ref float finalvalue) { par.TryGetValue(Audio.Text(name), out value); finalvalue = value; return RESULT.OK; }
        static void Ear(ATTRIBUTES_3D a, VECTOR at) { Audio.Ear = a; Audio.EarAt = at; }
        public static RESULT FMOD_Studio_System_SetListenerAttributes(IntPtr system, int listener, ref ATTRIBUTES_3D attributes, IntPtr zero) { if (listener == 0) Ear(attributes, attributes.position); return RESULT.OK; }
        public static RESULT FMOD_Studio_System_SetListenerAttributes(IntPtr system, int listener, ref ATTRIBUTES_3D attributes, ref VECTOR attenuationposition) { if (listener == 0) Ear(attributes, attenuationposition); return RESULT.OK; }
        public static RESULT FMOD_Studio_System_GetListenerAttributes(IntPtr system, int listener, ref ATTRIBUTES_3D attributes, IntPtr zero) { attributes = Audio.Ear; return RESULT.OK; }
        public static RESULT FMOD_Studio_System_GetListenerAttributes(IntPtr system, int listener, ref ATTRIBUTES_3D attributes, ref VECTOR attenuationposition) { attributes = Audio.Ear; attenuationposition = Audio.EarAt; return RESULT.OK; }
        public static RESULT FMOD_Studio_System_GetNumListeners(IntPtr system, ref int numlisteners) { numlisteners = 1; return RESULT.OK; }
    }
    [For("FMOD.Studio.EventDescription")] public static class DescriptionCalls
    {
        public static bool FMOD_Studio_EventDescription_IsValid(IntPtr eventdescription) => Audio.Get(eventdescription) != null;
        public static RESULT FMOD_Studio_EventDescription_GetID(IntPtr eventdescription, ref GUID id) { var o = Audio.Get(eventdescription); if (o != null) id = o.id; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventDescription_GetPath(IntPtr eventdescription, IntPtr path, int size, ref int retrieved) => Audio.Get(eventdescription) is { } o ? Audio.Copy(o.path, path, size, ref retrieved) : RESULT.ERR_INVALID_HANDLE;
        public static RESULT FMOD_Studio_EventDescription_GetLength(IntPtr eventdescription, ref int length) { var o = Audio.Get(eventdescription); if (o != null) length = (int)(o.e.length / 48); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventDescription_IsOneshot(IntPtr eventdescription, ref bool oneshot) { var o = Audio.Get(eventdescription); oneshot = o?.e?.oneshot ?? true; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventDescription_Is3D(IntPtr eventdescription, ref bool is3D) { is3D = Audio.Get(eventdescription)?.is3D ?? false; return RESULT.OK; }
        public static RESULT FMOD_Studio_EventDescription_GetMinMaxDistance(IntPtr eventdescription, ref float min, ref float max) { var o = Audio.Get(eventdescription); if (o != null) { min = o.min; max = o.max; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventDescription_GetInstanceCount(IntPtr eventdescription, ref int count) { var o = Audio.Get(eventdescription); if (o != null) count = Audio.Count(o); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventDescription_LoadSampleData(IntPtr eventdescription) => RESULT.OK;
        public static RESULT FMOD_Studio_EventDescription_UnloadSampleData(IntPtr eventdescription) => RESULT.OK;
        public static RESULT FMOD_Studio_EventDescription_CreateInstance(IntPtr eventdescription, ref IntPtr instance) { var d = Audio.Get(eventdescription); if (d?.e == null) return RESULT.ERR_INVALID_HANDLE; instance = Audio.Make(d).handle; return RESULT.OK; }
        public static RESULT FMOD_Studio_EventDescription_GetSampleLoadingState(IntPtr eventdescription, ref LOADING_STATE state) { state = LOADING_STATE.LOADED; return RESULT.OK; }
    }
    [For("FMOD.Studio.EventInstance")] public static class InstanceCalls
    {
        static Audio.Obj G(IntPtr p) => Audio.Get(p);
        public static bool FMOD_Studio_EventInstance_IsValid(IntPtr _event) => G(_event) != null;
        public static RESULT FMOD_Studio_EventInstance_GetDescription(IntPtr _event, ref IntPtr description) { var o = G(_event); if (o != null) description = o.desc.handle; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetVolume(IntPtr _event, ref float volume, IntPtr zero) { var o = G(_event); if (o != null) volume = o.volume; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetVolume(IntPtr _event, ref float volume, ref float finalvolume) { var o = G(_event); if (o != null) volume = finalvolume = o.volume; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetVolume(IntPtr _event, float volume) { var o = G(_event); if (o != null) { o.volume = volume; o.i.volume = volume; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetPitch(IntPtr _event, float pitch) { var o = G(_event); if (o != null) { o.pitch = pitch; o.i.pitch = pitch; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetPaused(IntPtr _event, ref bool paused) { var o = G(_event); if (o != null) paused = o.paused; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetPaused(IntPtr _event, bool paused) { var o = G(_event); if (o != null) { o.paused = paused; o.i.paused = paused; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_Start(IntPtr _event) { var o = G(_event); if (o != null) Audio.Start(o); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_Stop(IntPtr _event, STOP_MODE mode) { var o = G(_event); if (o != null) lock (Mix.Gate) o.i.Stop(mode == STOP_MODE.ALLOWFADEOUT); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_Release(IntPtr _event) { var o = G(_event); if (o != null) { o.released = true; if (o.i.dead) Audio.Free(o); } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetTimelinePosition(IntPtr _event, ref int position) { var o = G(_event); if (o != null) position = (int)((o.i.dead ? o.seek : o.i.pos) / 48); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetTimelinePosition(IntPtr _event, int position) { var o = G(_event); if (o != null) lock (Mix.Gate) if (o.i.dead) o.seek = position * 48L; else o.i.Seek(position * 48L); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetPlaybackState(IntPtr _event, ref PLAYBACK_STATE state) { var o = G(_event); state = o == null ? PLAYBACK_STATE.STOPPED : Audio.State(o); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetParameterByName(IntPtr _event, byte[] name, ref float value, ref float finalvalue) { var o = G(_event); if (o != null) { o.par.TryGetValue(Audio.Text(name), out value); finalvalue = value; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetParameterByName(IntPtr _event, byte[] name, float value, bool ignoreseekspeed) { var o = G(_event); if (o != null) Audio.Set(o, Audio.Text(name), value); return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_Set3DAttributes(IntPtr _event, ref ATTRIBUTES_3D attributes) { var o = G(_event); if (o != null) o.at = attributes; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_Get3DAttributes(IntPtr _event, ref ATTRIBUTES_3D attributes) { var o = G(_event); if (o != null) attributes = o.at; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetCallback(IntPtr _event, EVENT_CALLBACK callback, EVENT_CALLBACK_TYPE callbackmask) { var o = G(_event); if (o != null) { o.callback = callback; o.mask = callbackmask; } return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_GetUserData(IntPtr _event, ref IntPtr userdata) { var o = G(_event); if (o != null) userdata = o.user; return Audio.Has(o); }
        public static RESULT FMOD_Studio_EventInstance_SetUserData(IntPtr _event, IntPtr userdata) { var o = G(_event); if (o != null) o.user = userdata; return Audio.Has(o); }
    }
    [For("FMOD.Studio.Bus")] public static class BusCalls
    {
        static Audio.Obj G(IntPtr p) => Audio.Get(p);
        public static bool FMOD_Studio_Bus_IsValid(IntPtr bus) => G(bus) != null;
        public static RESULT FMOD_Studio_Bus_GetVolume(IntPtr bus, ref float volume, ref float finalvolume) { var o = G(bus); if (o != null) volume = finalvolume = o.volume; return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_SetVolume(IntPtr bus, float volume) { var o = G(bus); if (o != null) { o.volume = volume; Audio.Bus(o); } return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_GetPaused(IntPtr bus, ref bool paused) { var o = G(bus); if (o != null) paused = o.paused; return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_SetPaused(IntPtr bus, bool paused) { var o = G(bus); if (o != null) { o.paused = paused; Audio.Bus(o); } return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_GetMute(IntPtr bus, ref bool mute) { var o = G(bus); if (o != null) mute = o.muted; return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_SetMute(IntPtr bus, bool mute) { var o = G(bus); if (o != null) { o.muted = mute; Audio.Bus(o); } return Audio.Has(o); }
        public static RESULT FMOD_Studio_Bus_StopAllEvents(IntPtr bus, STOP_MODE mode) { var o = G(bus); if (o != null) Audio.StopAll(o, mode == STOP_MODE.ALLOWFADEOUT); return Audio.Has(o); }
    }
    [For("FMOD.Studio.VCA")] public static class VcaCalls
    {
        public static bool FMOD_Studio_VCA_IsValid(IntPtr vca) => Audio.Get(vca) != null;
        public static RESULT FMOD_Studio_VCA_GetVolume(IntPtr vca, ref float volume, ref float finalvolume) { var o = Audio.Get(vca); if (o != null) volume = finalvolume = o.volume; return Audio.Has(o); }
        public static RESULT FMOD_Studio_VCA_SetVolume(IntPtr vca, float volume) { var o = Audio.Get(vca); if (o != null) o.volume = volume; return Audio.Has(o); }
    }
    [For("FMOD.Studio.Util")] public static class UtilCalls { public static RESULT FMOD_Studio_ParseID(byte[] idString, ref GUID id) { if (!Guid.TryParse(Audio.Text(idString), out var g)) return RESULT.ERR_INVALID_PARAM; var b = g.ToByteArray(); id = new GUID { Data1 = BitConverter.ToInt32(b, 0), Data2 = BitConverter.ToInt32(b, 4), Data3 = BitConverter.ToInt32(b, 8), Data4 = BitConverter.ToInt32(b, 12) }; return RESULT.OK; } }
    [For("FMOD.Studio.Bank")] public static class BankCalls
    {
        public static bool FMOD_Studio_Bank_IsValid(IntPtr bank) => Audio.Get(bank) != null;
        public static RESULT FMOD_Studio_Bank_LoadSampleData(IntPtr bank) => RESULT.OK;
        public static RESULT FMOD_Studio_Bank_GetLoadingState(IntPtr bank, ref LOADING_STATE state) { state = LOADING_STATE.LOADED; return RESULT.OK; }
        public static RESULT FMOD_Studio_Bank_GetSampleLoadingState(IntPtr bank, ref LOADING_STATE state) { state = LOADING_STATE.LOADED; return RESULT.OK; }
    }
}
