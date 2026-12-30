using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Fika.Core.Main.Players;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using UnityEngine;

namespace Hawks.HighTableBattlePass.Sync;

public struct BowEvent : INetSerializable
{
    public byte Kind;
    public int Player,
        Sequence,
        Velocity,
        Gravity,
        Damage;
    public string Id,
        Value;
    public float Power;
    public Vector3 Point,
        Axis;

    public void Serialize(NetDataWriter w)
    {
        w.Put(Kind);
        w.Put(Player);
        w.Put(Sequence);
        w.Put(Velocity);
        w.Put(Gravity);
        w.Put(Damage);
        w.Put(Id ?? "");
        w.Put(Value ?? "");
        w.Put(Power);
        w.Put(Point.x);
        w.Put(Point.y);
        w.Put(Point.z);
        w.Put(Axis.x);
        w.Put(Axis.y);
        w.Put(Axis.z);
    }

    public void Deserialize(NetDataReader r)
    {
        Kind = r.GetByte();
        Player = r.GetInt();
        Sequence = r.GetInt();
        Velocity = r.GetInt();
        Gravity = r.GetInt();
        Damage = r.GetInt();
        Id = r.GetString();
        Value = r.GetString();
        Power = r.GetFloat();
        Point.x = r.GetFloat();
        Point.y = r.GetFloat();
        Point.z = r.GetFloat();
        Axis.x = r.GetFloat();
        Axis.y = r.GetFloat();
        Axis.z = r.GetFloat();
    }
}

public static class Link
{
    const byte Request = 1,
        Options = 2,
        Motion = 3,
        Spawn = 4;
    const DeliveryMethod Order = DeliveryMethod.ReliableOrdered;
    static IFikaNetworkManager net;
    static bool Host => net is FikaServer;
    static int sequence;
    static bool ready;
    static readonly Dictionary<NetPeer, int> last = new();
    static readonly Dictionary<string, BowEvent> published = new();
    static readonly Dictionary<int, BowEvent> poses = new();
    static readonly Dictionary<int, BowEvent> lasers = new();

    public static void Start()
    {
        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(Create);
        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(Destroy);
        FikaEventDispatcher.SubscribeEvent<FikaRaidStartedEvent>(_ =>
        {
            ready = true;
            Sync();
        });
        FikaEventDispatcher.SubscribeEvent<PeerConnectedEvent>(e =>
        {
            if (ReferenceEquals(e.NetworkManager, net))
                Sync();
        });
        try
        {
            new TwinChambers().Enable();
        }
        catch (Exception e)
        {
            Debug.LogError("[High Table] Fika twin chambers unavailable: " + e);
        }
        BowSettings.Changed += () =>
        {
            if (Host)
                Sync();
        };
    }

    static void Reset()
    {
        net = null;
        ready = false;
        sequence = 0;
        last.Clear();
        published.Clear();
        poses.Clear();
        lasers.Clear();
        CompoundBow.ResetNetwork();
    }

    static void Create(FikaNetworkManagerCreatedEvent e)
    {
        Reset();
        net = e.Manager;
        CompoundBow.NetworkRequired = true;
        if (Host)
            net.RegisterPacket<BowEvent, NetPeer>(Receive);
        else
            net.RegisterPacket<BowEvent>(Apply);
        CompoundBow.HostRaid = Host;
        CompoundBow.Observed = p => p && !p.IsYourPlayer && (!Host || !p.IsAI);
        CompoundBow.ActionSender = Send;
        CompoundBow.ShareArrow = Publish;
    }

    static void Destroy(FikaNetworkManagerDestroyedEvent e)
    {
        if (!ReferenceEquals(e.Manager, net))
            return;
        try
        {
            net.UnregisterPacket<BowEvent>();
        }
        finally
        {
            Reset();
        }
    }

    static BowEvent Settings()
    {
        var (speed, gravity, damage) = BowSettings.Local;
        return new()
        {
            Kind = Options,
            Velocity = speed,
            Gravity = gravity,
            Damage = damage,
        };
    }

    static void Sync()
    {
        if (net == null)
            return;
        var m = Host ? Settings() : new BowEvent { Kind = Request, Sequence = ready ? 1 : 0 };
        net.SendData(ref m, Order);
    }

    static void Publish(string id, string template, Vector3 point, Vector3 axis)
    {
        if (!Host)
            return;
        var msg = new BowEvent
        {
            Kind = Spawn,
            Id = id,
            Value = template,
            Point = point,
            Axis = axis,
        };
        if (published.TryAdd(id, msg))
            net.SendData(ref msg, Order);
    }

    // Only items still registered in the live world are eligible for a join snapshot.
    static void Snapshot(NetPeer peer)
    {
        if (!Singleton<GameWorld>.Instantiated)
            return;
        var list = Singleton<GameWorld>.Instance.LootList;
        if (list == null)
            return;
        for (int i = 0; i < list.Count; i++)
        {
            var item = list[i]?.TryCast<LootItem>();
            if (!item || item.ItemId == null || !published.TryGetValue(item.ItemId, out var msg))
                continue;
            if (item.ItemOwner?.RootItem?.Id != item.ItemId)
                continue;
            msg.Axis = item.transform.rotation * Vector3.down;
            msg.Point = item.transform.position + msg.Axis * (CompoundBow.Length(msg.Value) - .05f);
            net.SendDataToPeer(ref msg, Order, peer);
        }
        foreach (var laser in lasers.Values)
        {
            var m = laser;
            net.SendDataToPeer(ref m, Order, peer);
        }
        foreach (var pose in poses.Values)
        {
            var m = pose;
            net.SendDataToPeer(ref m, Order, peer);
        }
    }

    static bool Allowed(string value) =>
        value
            is "FullBowOn"
                or "Release"
                or "CancelFullBow"
                or "RX8Swap"
                or "RX8Insert"
                or "RX8Remove"
                or "ChangeClip"
                or "AimChangeClip"
                or "AimFullChangeClip"
                or "Inspect"
                or "Stiletto"
                or "StilettoAlt"
                or "RangeOn"
                or "RangeOff";

    static void Remember(BowEvent m)
    {
        if (m.Value is "RangeOn" or "RangeOff")
        {
            lasers[m.Player] = m;
            return;
        }
        if (m.Value == "FullBowOn")
            poses[m.Player] = m;
        else if (m.Value is not ("RangeOn" or "RangeOff"))
            poses.Remove(m.Player);
    }

    static void Send(Player p, string action, float power)
    {
        if (!Allowed(action) || !p || !p.IsYourPlayer || net?.CoopHandler?.Players == null)
            return;
        foreach (var pair in net.CoopHandler.Players)
        {
            if (!pair.Value || pair.Value.Pointer != p.Pointer)
                continue;
            var msg = new BowEvent
            {
                Kind = Motion,
                Player = pair.Key,
                Value = action,
                Power = power,
                Sequence = ++sequence,
            };
            if (Host)
                Remember(msg);
            net.SendData(ref msg, Order);
            return;
        }
    }

    static void Receive(BowEvent m, NetPeer peer)
    {
        if (!Host || peer == null)
            return;
        if (m.Kind == Request)
        {
            var opt = Settings();
            net.SendDataToPeer(ref opt, Order, peer);
            if (m.Sequence == 1 && peer.Player)
                Snapshot(peer);
            return;
        }
        if (
            m.Kind != Motion
            || !peer.Player
            || peer.Player.NetId != m.Player
            || !Allowed(m.Value)
            || !(m.Power >= 0 && m.Power <= 1)
            || m.Sequence <= last.GetValueOrDefault(peer)
        )
            return;
        last[peer] = m.Sequence;
        Remember(m);
        CompoundBow.RemoteAction(peer.Player, m.Value, m.Power);
        net.SendData(ref m, Order, peer);
    }

    static void Apply(BowEvent m)
    {
        if (net == null || Host)
            return;
        if (
            m.Kind == Options
            && m.Velocity is >= 1 and <= 500
            && m.Gravity is >= 1 and <= 500
            && m.Damage is >= 1 and <= 500
        )
            BowSettings.Remote = (m.Velocity, m.Gravity, m.Damage);
        if (
            m.Kind == Motion
            && Allowed(m.Value)
            && net.CoopHandler?.Players != null
            && net.CoopHandler.Players.TryGetValue(m.Player, out var player)
        )
            CompoundBow.RemoteAction(player, m.Value, m.Power);
        if (
            m.Kind == Spawn
            && ready
            && m.Id?.Length == 24
            && m.Axis.sqrMagnitude is > .9f and < 1.1f
            && float.IsFinite(m.Point.sqrMagnitude)
            && !CompoundBow.ReceiveArrow(m.Id, m.Value, m.Point, m.Axis)
        )
            Debug.LogWarning("[High Table] Could not register Fika arrow " + m.Id);
    }
}
