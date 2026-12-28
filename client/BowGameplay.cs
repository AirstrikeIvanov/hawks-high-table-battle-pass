using EFT.InventoryLogic;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

// SOL MainAttrId is zero-based. Sample the unweighted Unreal cubic keys.
internal sealed class BowGameplay
{
    static readonly Keyframe[] Hip =
    {
        new(-40.0f, 1.5f, -0.0020546583f, -0.0020546583f),
        new(0.0f, 1.0f, -0.020069148f, -0.020069148f),
        new(10.0f, 0.83f, -0.015256431f, -0.015256431f),
        new(32.0f, 0.6f, -0.008088458f, -0.008088458f),
        new(100.0f, 0.3f, -0.00043126268f, -0.00043126268f),
    };
    static readonly Keyframe[] Ads =
    {
        new(0.0f, 0.8f, -0.0001430524f, -0.0001430524f),
        new(12.1f, 0.75f, -0.01276495f, -0.01276495f),
        new(22.0f, 0.63f, -0.009402879f, -0.009402879f),
        new(35.0f, 0.48f, -0.0109637035f, -0.0109637035f),
        new(50.0f, 0.35f, -0.005058902f, -0.005058902f),
        new(60.0f, 0.29f, -0.006041213f, -0.006041213f),
        new(70.0f, 0.23f, -0.0034955936f, -0.0034955936f),
        new(80.0f, 0.195f, -0.0035000003f, -0.0035000003f),
        new(90.0f, 0.16f, -0.0032499998f, -0.0032499998f),
        new(100.0f, 0.13f, 0.0f, 0.0f),
    };
    static readonly Keyframe[] Sway =
    {
        new(-16.0f, 1.6f, -0.03989537f, -0.09123861f),
        new(0.0f, 1.0f, -0.001123658f, -0.0734062f),
        new(16.0f, 0.3f, 0.0f, -3.9398327f),
    };

    static float Sample(Keyframe[] keys, float x)
    {
        if (x <= keys[0].time)
            return keys[0].value;
        for (int i = 1; i < keys.Length; i++)
        {
            var b = keys[i];
            if (x > b.time)
                continue;
            var a = keys[i - 1];
            float dt = b.time - a.time,
                u = (x - a.time) / dt,
                v = 1 - u;
            return (1 + 2 * u) * v * v * a.value
                + u * v * v * dt * a.outTangent
                + (1 + 2 * v) * u * u * b.value
                - u * u * v * dt * b.inTangent;
        }
        return keys[^1].value;
    }

    internal readonly float AimTime,
        SwayScale,
        HipScale;
    readonly bool precise,
        stable;
    readonly float speedFactor;
    internal float LaunchSpeed => FullSpeed * speedFactor;

    internal BowGameplay(Weapon gun)
    {
        int velocity = 0;
        int hip = 0,
            handling = 0,
            stability = 0;
        bool light = false;
        foreach (var slot in gun.Slots)
        {
            if (slot.ContainedItem == null)
                continue;
            switch (slot.ContainedItem.TemplateId.ToString())
            {
                case "d946989c03b153ccd123b9f1":
                    velocity += 20;
                    break;
                case "3c596ef5f15622271f563270":
                    velocity -= 3;
                    handling += 8;
                    stability += -4;
                    light = true;
                    precise = true;
                    break; // 680002
                case "58f90722ae4ff788915094c1":
                    velocity += 25;
                    stability += 10;
                    precise = true;
                    break; // 680003
                case "3513f3ef9246e3bd8e59d888":
                    stable = true;
                    hip += -8;
                    handling += 4;
                    stability += 4;
                    break; // 690002
                case "01149d7d1f6a5b9da8e7855f":
                    hip += 24;
                    handling += 12;
                    break; // 690003
                case "24a4c09f6631c6c03530a220":
                    hip += 12;
                    handling += 5;
                    stability += -2;
                    break; // 740001
                case "e940b43e179d548052c449e2":
                    velocity += 15;
                    hip += -16;
                    handling += 4;
                    stability += 6;
                    break; // 740002
                case "53e1102880c1ff94caf4d74e":
                    handling += -4;
                    break; // 790001
                case "da2665e24fe14ba0034338c0":
                    hip += -8;
                    stability += 4;
                    break; // 200095
                case "7683c2d9aac854024e1f0b1f":
                    handling += -2;
                    break; // 200104
            }
        }
        speedFactor = (100 + velocity) / 100f;
        AimTime = Sample(Ads, 66 + handling);
        SwayScale = Sample(Sway, stability);
        HipScale = Sample(Hip, hip) * (light ? .2f / 1.2f : 1f);
    }

    internal Vector3 Spread(Vector3 axis, Vector3 direction, bool ads, bool multi)
    {
        // Scale the native cone only. Multiple Arrow has its own spread IDs.
        if (
            multi
            || axis.sqrMagnitude < .01f
            || Vector3.Dot(axis.normalized, direction.normalized) < .95f
        )
            return direction;
        float ratio = ads ? (precise ? 0f : 1f) : HipScale;
        if (stable)
            ratio *= .7f;
        return Vector3.SlerpUnclamped(axis.normalized, direction.normalized, ratio)
            * direction.magnitude;
    }

    internal static float FullSpeed => BowSettings.Speed;

    // Only bow arrows use reduced gravity.
    internal static float GravityScale => BowSettings.Gravity;

    internal static (float speed, float damage) Rates(float charge, bool multi)
    {
        float minimum = multi ? .67f : .5f;
        float speed = minimum + (1f - minimum) * System.Math.Clamp(charge, 0f, 1f);
        float damage =
            multi || charge >= .95f ? 1f
            : charge >= .45f ? .9f
            : .85f;
        return (speed, damage);
    }
}
