using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal sealed partial class BowRig
{
    readonly bool thirdView;
    readonly Model motion;
    float strideTime;
    bool sprintLoop,
        aimRelease;
    Vector3 springShift,
        springTurn;
    Quaternion reference;
    bool trackingRotation;

    void SampleHands(string action, float time)
    {
        if (hands == null)
            return;
        bool sprint =
            (action == "Idle" || action == "RX8Idle")
            && (owner.IsSprintEnabled || owner.ProceduralWeaponAnimation?.Sprint == true);
        if (sprint)
        {
            if (!sprintLoop)
                strideTime = Time.time;
            time = Mathf.Repeat(Time.time - strideTime, .5f);
            action = "SprintLoop";
        }
        sprintLoop = sprint;
        hands.Sample(action, time);
    }

    // Use the player's procedurally animated hands, not the camera/head bob.
    void ReadMovement()
    {
        var source = owner.ProceduralWeaponAnimation?.HandsContainer;
        var shift = Vector3.zero;
        var turn = Vector3.zero;
        if (source != null && follow && !lowering)
        {
            var weapon = source.WeaponRoot;
            if (weapon && !owner.IsLooking && !sprintLoop && !Aiming)
            {
                var local =
                    Quaternion.Inverse(owner.HandsRotation) * BeforeCollision(weapon.rotation);
                if (!trackingRotation)
                    reference = local;
                trackingRotation = true;
                reference = Quaternion.Slerp(
                    reference,
                    local,
                    1f - Mathf.Exp(-3f * Time.deltaTime)
                );
                var relative = local * Quaternion.Inverse(reference);
                var angles = relative.eulerAngles;
                turn = Vector3.ClampMagnitude(
                    new Vector3(
                        Mathf.DeltaAngle(0, angles.x),
                        Mathf.DeltaAngle(0, angles.y),
                        Mathf.DeltaAngle(0, angles.z)
                    ),
                    5f
                );
            }
            else
                trackingRotation = false;
            var p = source.HandsPosition;
            var r = source.HandsRotation;
            if (p != null)
                shift = Vector3.ClampMagnitude(p.Current - p.Zero, .038f);
            if (r != null && turn.sqrMagnitude < .0001f)
                turn = Vector3.ClampMagnitude(r.Current - r.Zero, 6f);
        }
        else
            trackingRotation = false;
        float smooth = 1f - Mathf.Exp(-32f * Time.deltaTime);
        springShift = Vector3.Lerp(springShift, shift, smooth);
        springTurn = Vector3.Lerp(springTurn, turn, smooth);
    }

    void PresentThird()
    {
        if (!root || !owner || hands == null)
            return;
        hands.Restore();
        var dir = owner.LookDirection;
        if (dir.sqrMagnitude < .01f)
            dir = owner.transform.forward;
        var facing = Quaternion.LookRotation(dir, owner.transform.up);
        // The 3P take uses the shoulder midpoint, not a camera position.
        var tr = root.transform;
        tr.SetPositionAndRotation(
            hands.Shoulders + facing * (modelPosition - Vector3.forward * .085f),
            facing * modelRotation
        );
        hands.Apply(
            lowering || follow || seated,
            releaseAttached && (follow || lowering || seated) ? bones[49] : null,
            facing * Vector3.forward,
            0,
            0,
            seated ? seatWeight : 1
        );
        var nock = tr.TransformPoint(arrowPosition);
        if (handCarry > 0 && hands.NockPoint(out var grip))
            nock = Vector3.Lerp(nock, grip, handCarry);
        arrowModel.position = nock;
        if (socket)
            socket.SetPositionAndRotation(nock, arrowModel.rotation);
    }
}
