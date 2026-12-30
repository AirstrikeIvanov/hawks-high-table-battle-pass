using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using UnityEngine;

[assembly: InternalsVisibleTo("Hawks.HighTableBattlePass.Fika")]

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    internal static bool NetworkRequired,
        HostRaid;
    internal static Func<Player, bool> Observed;
    internal static Action<Player, string, float> ActionSender;
    internal static Action<string, string, Vector3, Vector3> ShareArrow;
    static readonly ArrowRegistry receivedArrows = new();

    // Charge belongs to the equipped weapon even if a headless host never builds its rig.
    static readonly Dictionary<string, Queue<(float time, float power)>> releases = new();

    static float TakePower(string weapon, float fallback)
    {
        if (!releases.TryGetValue(weapon, out var queue))
            return fallback;
        while (queue.TryDequeue(out var shot))
            if (Time.time - shot.time < 2f)
                return shot.power;
        return fallback;
    }

    internal static bool IsReplica(Player player) => Observed?.Invoke(player) == true;

    internal static void SendAction(Player p, string action, float power)
    {
        if (ActionSender == null)
            return;
        try
        {
            ActionSender(p, action, power);
        }
        catch (Exception e)
        {
            log.LogError("Fika bow action: " + e);
        }
    }

    internal static void ResetNetwork()
    {
        HostRaid = NetworkRequired = false;
        BowSettings.Remote = null;
        receivedArrows.Clear();
        releases.Clear();
        Observed = null;
        ActionSender = null;
        ShareArrow = null;
    }

    sealed partial class State
    {
        internal float replicaAt,
            replicaDuration,
            replicaOffset;

        internal void Replay(string name, float value)
        {
            if (stowing || !Controller)
                return;
            if (name == "RangeOn" || name == "RangeOff")
            {
                RangeOn = name == "RangeOn";
                return;
            }
            replicaDuration = 0;
            if (name == "CancelFullBow")
            {
                if (Rig != null)
                    Cancel();
                else
                    Drawing = false;
                return;
            }
            if (name == "FullBowOn")
            {
                Drawing = true;
                Play(name);
                Started = ActionTime;
                return;
            }
            Drawing = false;
            if (name is "RX8Swap" or "RX8Insert" or "RX8Remove")
            {
                replicaAt = Time.time;
                replicaOffset = name == "RX8Insert" ? 1.9333333f : 0;
                replicaDuration = name == "RX8Remove" ? 1.9333333f : 116f / 30f - replicaOffset;
                return;
            }
            if (name is "ChangeClip" or "AimChangeClip" or "AimFullChangeClip" or "Inspect")
                Play(name);
        }

        internal float TakePower()
        {
            replicaDuration = 0;
            return CompoundBow.TakePower(Controller.Weapon.Id, Drawing ? Charge() : 1f);
        }
    }

    internal static void RemoteAction(Player p, string action, float power)
    {
        if (!p || p.IsYourPlayer || p.HandsController == null)
            return;
        if (action is "Stiletto" or "StilettoAlt")
        {
            StilettoInspect.Remote(
                p.HandsController.TryCast<Player.KnifeController>(),
                action == "StilettoAlt"
            );
            return;
        }
        var fc = p.HandsController.TryCast<Player.FirearmController>();
        if (!fc || fc.Weapon?.TemplateId != Bow)
            return;
        if (action == "Release")
        {
            string id = fc.Weapon.Id;
            if (!releases.TryGetValue(id, out var queue))
                releases[id] = queue = new();
            if (queue.Count >= 8)
                queue.Dequeue();
            queue.Enqueue((Time.time, power));
            return;
        }
        if (!controllers.ContainsKey(fc.Pointer))
            BindController(fc, null);
        if (controllers.TryGetValue(fc.Pointer, out var state))
            state.Replay(action, power);
    }

    internal static bool ReceiveArrow(string id, string template, Vector3 position, Vector3 axis)
    {
        if (HostRaid || !NetworkRequired || !Singleton<GameWorld>.Instantiated)
            return false;
        var game = Singleton<GameWorld>.Instance;
        if (!game || game.MainPlayer?.TryCast<HideoutPlayer>() != null || game.LootList == null)
            return false;
        return receivedArrows.Register(id, ArrowKey(template), () =>
        {
            // A joining player's initial Fika world snapshot may already contain this item.
            EnsureArrowScene(game);
            for (int i = 0; i < game.LootList.Count; i++)
            {
                var existing = game.LootList[i]?.TryCast<LootItem>();
                if (existing?.ItemId != id)
                    continue;
                LightNock(existing.transform, axis.normalized, existing);
                return true;
            }
            var f = new Flight
            {
                Template = template,
                Length = Length(template),
                Direction = axis.normalized,
                point = position,
            };
            return f.Pickup(id);
        });
    }
}
