using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    static State localBow;

    internal sealed class DrawCue : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(
                typeof(BaseSoundPlayer),
                "PlayClipInternal",
                new[]
                {
                    typeof(AudioClip),
                    typeof(int),
                    typeof(float),
                    typeof(int),
                    typeof(bool),
                    typeof(float),
                }
            );

        [PatchPrefix]
        static bool Prefix(BaseSoundPlayer __instance, AudioClip __0)
        {
            var s = localBow;
            if (
                s == null
                || !s.Controller
                || !__0
                || s.Controller._weaponSoundPlayer?.Pointer != __instance.Pointer
            )
                return true;
            if (__0.name == "ht_compound_ADS_TakeOut")
            {
                if (!s.drawPlayed)
                    s.drawPlayed = s.PlayCue("ADS_TakeOut");
                return !s.drawPlayed;
            }
            if (__0.name == "ht_compound_Replace_Nock" && s.Action.EndsWith("ChangeClip"))
            {
                if (!s.nockPlayed)
                    s.nockPlayed = s.PlayCue("Replace_Nock");
                return !s.nockPlayed;
            }
            return true;
        }
    }

    sealed partial class State
    {
        internal bool drawPlayed,
            nockPlayed;
        GameObject audioRoot;
        readonly Dictionary<string, AudioSource> voices = new();
        readonly Dictionary<string, AudioClip> clips = new();
        float nextDrawAttempt;
        bool retriedCharge;

        AudioClip GetCue(string key)
        {
            if (
                clips.TryGetValue(key, out var clip)
                && clip
                && clip.loadState == AudioDataLoadState.Loaded
            )
                return clip;
            if (clip)
                Object.Destroy(clip);
            string resource = key == "prefire" ? "ht_compound_prefire" : "ht_rx8_" + key;
            using var r = new BinaryReader(
                typeof(BowRig).Assembly.GetManifestResourceStream(resource)
            );
            var data = new float[r.BaseStream.Length / 2];
            for (int i = 0; i < data.Length; i++)
                data[i] = r.ReadInt16() / 32768f;
            clip = AudioClip.Create(resource, data.Length / 2, 2, 48000, false);
            if (!clip.SetData(data, 0))
            {
                Object.Destroy(clip);
                throw new InvalidDataException(resource);
            }
            clips[key] = clip;
            return clip;
        }

        // Local handling sounds belong to this equip, not the replaceable skinned rig.
        internal bool PlayCue(string key, float pitch = 1, float offset = 0)
        {
            if (localBow != this || !Controller || !Controller._player || stowing)
                return false;
            try
            {
                if (!audioRoot)
                {
                    audioRoot = new GameObject("High Table bow audio");
                    audioRoot.transform.SetParent(Controller._player.transform, false);
                }
                if (!audioRoot.activeSelf)
                    audioRoot.SetActive(true);
                var clip = GetCue(key);
                if (!voices.TryGetValue(key, out var source) || !source)
                {
                    voices[key] = source = audioRoot.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                }
                source.enabled = true;
                if (!source.isActiveAndEnabled)
                    return false;
                source.Stop();
                source.spatialBlend = 0;
                source.priority = 32;
                source.mute = false;
                source.volume = .55f;
                source.pitch = pitch;
                source.clip = clip;
                source.timeSamples = Mathf.Clamp((int)(offset * 48000), 0, clip.samples - 1);
                source.Play();
                if (source.isPlaying)
                    return true;
                log.LogWarning($"Bow audio {key} did not start ({clip.loadState})");
            }
            catch (Exception e)
            {
                log.LogWarning("Bow audio " + key + ": " + e.Message);
            }
            return false;
        }

        void StartChargeAudio()
        {
            retriedCharge = false;
            PlayCue("prefire", (34f / 60f) / FullTime);
        }

        void StopChargeAudio()
        {
            if (voices.TryGetValue("prefire", out var src) && src)
                src.Stop();
        }

        internal void ClearAudio()
        {
            if (audioRoot)
            {
                audioRoot.SetActive(false);
                Object.Destroy(audioRoot);
            }
            foreach (var clip in clips.Values)
                if (clip)
                    Object.Destroy(clip);
            clips.Clear();
            voices.Clear();
        }

        void DrawAudio()
        {
            if (localBow != this || stowing)
                return;
            float now = Time.time;
            if (!drawPlayed && now >= nextDrawAttempt && now - drawAt >= .12f && now - drawAt < .6f)
            {
                nextDrawAttempt = now + .1f;
                drawPlayed = PlayCue("ADS_TakeOut");
            }
            if (!Drawing || retriedCharge || AudioListener.pause)
                return;
            float elapsed = now - Started;
            if (elapsed < .04f || elapsed >= FullTime)
                return;
            if (
                voices.TryGetValue("prefire", out var src)
                && src
                && src.isPlaying
                && !src.mute
                && !src.isVirtual
            )
                return;
            retriedCharge = true;
            float rate = (34f / 60f) / FullTime;
            bool ok = PlayCue("prefire", rate, elapsed * rate);
            log.LogInfo($"Bow audio charge recovery at {elapsed:F3}s: {ok}");
        }
    }
}

internal sealed partial class BowRig
{
    readonly List<MeshRenderer> magCopies = new();
    bool hasRX;
    float scanUntil,
        nextScan;
    Transform handItems;

    void ReleaseCopies()
    {
        foreach (var r in magCopies)
            if (r)
                r.forceRenderingOff = false;
        magCopies.Clear();
    }

    void HideNativeMags(bool swapping)
    {
        if (!hasRX || !owner)
            return;
        if (swapping)
            scanUntil = Time.time + .35f;
        if (swapping && !handItems && owner.IsYourPlayer)
        {
            var links = owner.HandsController?.HandsHierarchy;
            if (links)
                handItems = links.transform;
        }
        var bones = owner.PlayerBones;
        var l = bones.LeftPalm;
        var r = bones.RightPalm;
        for (int i = magCopies.Count - 1; i >= 0; i--)
        {
            var copy = magCopies[i];
            if (
                copy
                && (
                    copy.transform.IsChildOf(weaponRoot)
                    || (handItems && copy.transform.IsChildOf(handItems))
                    || (l && copy.transform.IsChildOf(l))
                    || (r && copy.transform.IsChildOf(r))
                )
            )
            {
                copy.forceRenderingOff = true;
                continue;
            }
            if (copy)
                copy.forceRenderingOff = false;
            magCopies.RemoveAt(i);
        }
        if (Time.time > scanUntil && Time.time < nextScan)
            return;
        nextScan = Time.time + .25f;
        void Scan(Transform parent)
        {
            if (!parent)
                return;
            foreach (var mr in parent.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (
                    !mr
                    || !mr.name.StartsWith("ht_bow_mag6_LOD", StringComparison.Ordinal)
                    || mr.forceRenderingOff
                )
                    continue;
                magCopies.Add(mr);
                mr.forceRenderingOff = true;
            }
        }
        Scan(weaponRoot);
        if (Time.time <= scanUntil)
        {
            Scan(l);
            Scan(r);
            Scan(handItems);
        }
    }
}
