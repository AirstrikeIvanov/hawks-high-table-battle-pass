using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal sealed partial class BowRig
{
    TrajectoryCalculator zeroPath;

    // Find the velocity direction that crosses the sight line at 25 m.
    // Integrate with the same ammunition, gravity and drag as the live arrow.
    Vector3 AimArrow(Vector3 offset, Ammo ammo, float speed)
    {
        float distance = offset.magnitude;
        if (distance < 1f || speed <= 0 || ammo == null)
            return offset;
        var line = offset / distance;
        var launch = offset;
        var path = zeroPath ??= new TrajectoryCalculator();
        for (int pass = 0; pass < 4; pass++)
        {
            path.Initialize(
                Vector3.zero,
                launch.normalized * speed,
                ammo.BulletMassGram,
                ammo.BulletDiameterMilimeters,
                ammo.BallisticCoeficient,
                false
            );
            try
            {
                path.gravity = Physics.gravity * BowGameplay.GravityScale;
                var prev = Vector3.zero;
                float last = 0;
                bool crossed = false;
                int limit = System.Math.Min(512, path.MaxAllowedLength);
                for (int i = 1; i < limit; i++)
                {
                    var p = path.Next().position;
                    float depth = Vector3.Dot(p, line);
                    if (!(depth > last))
                        return offset;
                    if (depth >= distance)
                    {
                        var error =
                            offset - Vector3.Lerp(prev, p, (distance - last) / (depth - last));
                        if (error.sqrMagnitude < 1e-8f)
                            return launch;
                        launch += error;
                        crossed = true;
                        break;
                    }
                    prev = p;
                    last = depth;
                }
                if (!crossed)
                    return offset;
            }
            finally
            {
                path.ClearClass();
            }
        }
        return launch;
    }
}
