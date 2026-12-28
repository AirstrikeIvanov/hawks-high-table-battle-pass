using System;
using System.Collections.Generic;
using System.IO;
using EFT;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal sealed class BowHands
{
    const int Stride = 121;
    static readonly Dictionary<string, float[]> Tracks = Read();

    static Dictionary<string, float[]> Read()
    {
        using var br = new BinaryReader(
            typeof(BowHands).Assembly.GetManifestResourceStream("ht_compound_hands")
        );
        var tracks = new Dictionary<string, float[]>();
        while (br.BaseStream.Position < br.BaseStream.Length)
        {
            int length = br.ReadInt32(),
                frames = br.ReadInt32();
            string key = System.Text.Encoding.UTF8.GetString(br.ReadBytes(length));
            var data = new float[Stride * frames];
            Buffer.BlockCopy(br.ReadBytes(data.Length * 4), 0, data, 0, data.Length * 4);
            tracks.Add(key, data);
        }
        foreach (var kv in BowRig.RxTracks.Hands)
            tracks.Add(kv.Key, kv.Value);
        return tracks;
    }

    float[] data;
    readonly float[] current = new float[Stride],
        prior = new float[Stride];
    float began,
        transition;
    bool sprinting;
    bool ready;
    int a,
        b;
    float alpha;

    Vector3 RawV(int i)
    {
        int j = b + i;
        i += a;
        return Vector3.Lerp(
            new(data[i], data[i + 1], data[i + 2]),
            new(data[j], data[j + 1], data[j + 2]),
            alpha
        );
    }

    Quaternion RawQ(int i)
    {
        int j = b + i;
        i += a;
        return Quaternion.Slerp(
            new(data[i], data[i + 1], data[i + 2], data[i + 3]),
            new(data[j], data[j + 1], data[j + 2], data[j + 3]),
            alpha
        );
    }

    Vector3 V(int i) => new(current[i], current[i + 1], current[i + 2]);

    Quaternion Q(int i) => new(current[i], current[i + 1], current[i + 2], current[i + 3]);

    sealed class Arm
    {
        readonly Transform upper,
            elbow,
            palm;
        readonly Transform[] digits = new Transform[15];

        public Arm(Transform hand, string side)
        {
            palm = hand;
            if (!palm)
                throw new InvalidOperationException(side + " player palm unavailable");
            for (var t = palm.parent; t; t = t.parent)
            {
                if (t.name.EndsWith("Forearm1", StringComparison.Ordinal))
                    elbow = t;
                if (t.name.EndsWith("Upperarm", StringComparison.Ordinal))
                {
                    upper = t;
                    break;
                }
            }
            if (!upper || !elbow)
                throw new InvalidOperationException("Incomplete player arm " + palm.name);
            foreach (var t in palm.GetComponentsInChildren<Transform>(true))
            {
                string name = t.name;
                if (!name.Contains(side + "Digit") || name.Length < 2)
                    continue;
                int k = name[^2] - '1',
                    j = name[^1] - '1';
                if (k >= 0 && k < 5 && j >= 0 && j < 3)
                    digits[3 * k + j] = t;
            }
        }

        readonly Transform[] chain = new Transform[20];
        readonly Quaternion[] saved = new Quaternion[20],
            applied = new Quaternion[20];
        bool posed;

        public void Native(float weight)
        {
            for (int i = 0; i < chain.Length; i++)
                if (chain[i])
                    chain[i].localRotation = applied[i] = Quaternion.Slerp(
                        applied[i],
                        saved[i],
                        weight
                    );
        }

        public void Restore()
        {
            if (!posed)
                return;
            for (int i = 0; i < chain.Length; i++)
            {
                var node = chain[i];
                if (node && Mathf.Abs(Quaternion.Dot(node.localRotation, applied[i])) > .999999f)
                    node.localRotation = saved[i];
            }
            posed = false;
        }

        public Vector3 Limit(Vector3 target, float rest = 0f)
        {
            var start = upper.position;
            var length =
                (elbow.position - start).magnitude + (palm.position - elbow.position).magnitude;
            float cap = Mathf.Max(.001f, length - .004f);
            if (rest <= 0)
                return start + Vector3.ClampMagnitude(target - start, cap);
            // C1 soft extension near the limit instead of locking the elbow straight.
            var delta = target - start;
            float d = delta.magnitude,
                band = Mathf.Min(.055f, cap * .25f);
            float edge = cap - band;
            if (d <= edge)
                return target;
            float soft = edge + band * .65f * (1f - Mathf.Exp(-(d - edge) / (band * .65f)));
            return start + delta * (Mathf.Lerp(Mathf.Min(d, cap), soft, rest) / d);
        }

        public Vector3 Shoulder => upper.position;
        public Vector3 Wrist => palm.position;

        public bool Pinch(out Vector3 point)
        {
            point = default;
            if (!digits[2] || !digits[5])
                return false;
            var thumb = digits[2].position - digits[2].right * .018f;
            var index = digits[5].position - digits[5].right * .015f;
            point = (thumb + index) * .5f;
            return true;
        }

        void Touch(int first, float length, Vector3 target)
        {
            var tip = digits[first + 2];
            if (!tip || !digits[first] || !digits[first + 1])
                return;
            var start = tip.position - tip.right * length;
            if ((start - target).sqrMagnitude > .0025f)
                return;
            for (int pass = 0; pass < 6; pass++)
            for (int i = first + 2; i >= first; i--)
            {
                var joint = digits[i];
                var delta = target - joint.position;
                var reach = tip.position - tip.right * length - joint.position;
                if (delta.sqrMagnitude < 1e-7f || reach.sqrMagnitude < 1e-7f)
                    continue;
                var rot = Quaternion.FromToRotation(reach, delta);
                joint.rotation =
                    Quaternion.RotateTowards(Quaternion.identity, rot, 9f) * joint.rotation;
            }
        }

        // Limit only the 3P elbow swivel. Preserve the wrist target and both arm lengths.
        float swivel;
        bool hasSwivel;
        float supportRoll;
        bool supportReady;

        Vector3 ThirdBend(
            BowHands track,
            Vector3 start,
            Vector3 axis,
            Vector3 hint,
            float along,
            float radius
        )
        {
            var up = track.player.transform.up;
            var outward = start - track.Shoulders;
            var down = Vector3.ProjectOnPlane(-up, axis);
            float vertical = down.magnitude;
            var side = Vector3.ProjectOnPlane(outward, axis);
            if (vertical < .001f)
                return side.sqrMagnitude > 1e-7f ? side.normalized : hint.normalized;
            down /= vertical;
            var lateral = Vector3.Cross(axis, down);
            if (Vector3.Dot(lateral, outward) < 0)
                lateral = -lateral;
            // Keep the elbow below shoulder level plus 35 mm where reach permits.
            float limit =
                Mathf.Acos(
                    Mathf.Clamp(
                        (along * Vector3.Dot(axis, up) - .035f)
                            / Mathf.Max(.00001f, radius * vertical),
                        -1,
                        1
                    )
                ) * Mathf.Rad2Deg;
            float want =
                Mathf.Atan2(Vector3.Dot(hint, lateral), Vector3.Dot(hint, down)) * Mathf.Rad2Deg;
            if (want < -90f)
                want = 0f;
            want = Mathf.Clamp(want, -12f, 78f);
            swivel = hasSwivel ? Mathf.MoveTowards(swivel, want, 360f * Time.deltaTime) : want;
            hasSwivel = true;
            swivel = Mathf.Clamp(swivel, -limit, limit);
            float sideWeight = Mathf.SmoothStep(
                0,
                1,
                Mathf.Abs(Vector3.Dot(lateral, outward)) / .06f
            );
            float angle = swivel * sideWeight * Mathf.Deg2Rad;
            var pole = down * Mathf.Cos(angle) + lateral * Mathf.Sin(angle);
            // The projected down vector has no stable direction near vertical reach.
            if (vertical < .2f && side.sqrMagnitude > 1e-7f)
                pole = Vector3.Slerp(side.normalized, pole, Mathf.SmoothStep(0, 1, vertical / .2f));
            return Vector3.ProjectOnPlane(pole, axis).normalized;
        }

        public void Pose(BowHands track, int offset, Transform release = null, float seat = 1)
        {
            var model = track.bow;
            chain[0] = upper;
            chain[1] = elbow;
            chain[2] = palm.parent.parent;
            chain[3] = palm.parent;
            chain[4] = palm;
            Array.Copy(digits, 0, chain, 5, 15);
            for (int i = 0; i < chain.Length; i++)
                if (chain[i])
                    saved[i] = chain[i].localRotation;
            var start = upper.position;
            var line = Limit(model.TransformPoint(track.V(offset))) - start;
            float l = Vector3.Distance(start, elbow.position);
            float r =
                Vector3.Distance(elbow.position, chain[2].position)
                + Vector3.Distance(chain[2].position, chain[3].position)
                + Vector3.Distance(chain[3].position, palm.position);
            if (l < .001f || r < .001f || line.sqrMagnitude < 1e-7f)
                return;
            var axis = line.normalized;
            var bend = Vector3.ProjectOnPlane(
                model.TransformPoint(track.V(offset + 7)) - start,
                axis
            );
            if (bend.sqrMagnitude < .0001f)
                bend = Vector3.ProjectOnPlane(model.rotation * Vector3.back, axis);
            var distance = Math.Clamp(line.magnitude, Math.Abs(l - r) + .001f, l + r - .001f);
            float along = (distance * distance + l * l - r * r) / (2 * distance);
            float radius = MathF.Sqrt(Math.Max(0, l * l - along * along));
            float support = offset == 7 && track.thirdPerson ? track.restWeight : 0f;
            if (track.thirdPerson)
            {
                bend = ThirdBend(track, start, axis, bend, along, radius);
                if (support > 0)
                {
                    var side = (start - track.Shoulders).normalized;
                    var stable = Vector3.ProjectOnPlane(
                        -track.player.transform.up + .48f * side,
                        axis
                    );
                    if (stable.sqrMagnitude > .01f)
                        bend = Vector3.Slerp(bend, stable.normalized, support);
                }
            }
            else if (offset == 62 && track.adsElbow > 0)
            {
                // Swivel the right elbow around shoulder-to-wrist only. The
                // end points, wrist orientation and lengths stay unchanged.
                var up = track.player.transform.up;
                var down = Vector3.ProjectOnPlane(-up, axis);
                float extent = radius * down.magnitude;
                if (extent > 1e-5f && bend.sqrMagnitude > 1e-8f)
                {
                    down.Normalize();
                    var pole = bend.normalized;
                    float reachHeight = along * Vector3.Dot(axis, up);
                    float height = reachHeight + radius * Vector3.Dot(pole, up);
                    if (height > .035f)
                    {
                        float limit =
                            Mathf.Acos(Mathf.Clamp((reachHeight - .035f) / extent, -1, 1))
                            * Mathf.Rad2Deg;
                        var lateral = Vector3.Cross(axis, down);
                        if (Vector3.Dot(lateral, start - track.Shoulders) < 0)
                            lateral = -lateral;
                        float phase =
                            Mathf.Atan2(Vector3.Dot(pole, lateral), Vector3.Dot(pole, down))
                            * Mathf.Rad2Deg;
                        float target = phase < -90f ? limit : Mathf.Clamp(phase, -limit, limit);
                        float elbowAngle =
                            (phase + Mathf.DeltaAngle(phase, target) * track.adsElbow)
                            * Mathf.Deg2Rad;
                        bend = down * Mathf.Cos(elbowAngle) + lateral * Mathf.Sin(elbowAngle);
                    }
                }
            }
            var joint = axis * along + bend.normalized * radius;
            var lower = axis * distance - joint;
            // Correct flexion about the bow's long axis using the solved elbow.
            // The wrist and the grip move as a unit. The forearm and the bow axis stay fixed.
            if (offset == 7 && track.inspectWeight > 0)
            {
                var normal = model.forward;
                var palmAxis = Vector3.ProjectOnPlane(
                    model.rotation * (track.Q(10) * Vector3.left),
                    normal
                );
                var forearm = Vector3.ProjectOnPlane(lower.normalized, normal);
                if (forearm.sqrMagnitude > .04f && palmAxis.sqrMagnitude > .04f)
                {
                    float flexion = Vector3.SignedAngle(forearm, palmAxis, normal);
                    float target = Mathf.Clamp(flexion, -10f, 10f);
                    float correction =
                        Mathf.Clamp(target - flexion, -55f, 55f) * track.inspectWeight;
                    var pivot = model.TransformPoint(track.V(7));
                    model.RotateAround(pivot, normal, correction);
                }
            }
            var hinge = Vector3.Cross(lower, joint).normalized;
            if (hinge.sqrMagnitude < .5f)
                return;
            // EFT arms extend along -X and flex about -Z. Solve in absolute
            // space so a previous solve cannot become the next input rotation.
            upper.rotation = Quaternion.LookRotation(hinge, Vector3.Cross(joint, hinge));
            elbow.rotation = Quaternion.LookRotation(hinge, Vector3.Cross(lower, hinge));
            var wrist = model.rotation * track.Q(offset + 3);
            var reference = offset == 7 ? -1f : 1f;
            var roll = Quaternion.Inverse(elbow.rotation) * wrist;
            float angle = Mathf.DeltaAngle(0, Mathf.Atan2(roll.x, roll.w) * 2 * Mathf.Rad2Deg);
            float twist = Mathf.Clamp(Mathf.DeltaAngle(reference * 110f, angle), -95f, 95f);
            if (support > 0)
            {
                // Choose a continuous twist branch around the extended forearm.
                if (!supportReady)
                    supportRoll = twist;
                float next = supportRoll + Mathf.DeltaAngle(reference * 110f + supportRoll, angle);
                if (roll.x * roll.x + roll.w * roll.w > .0025f)
                    supportRoll = Mathf.MoveTowards(
                        supportRoll,
                        Mathf.Clamp(next, -95f, 95f),
                        160f * Time.deltaTime
                    );
                supportReady = true;
                twist = Mathf.Lerp(twist, supportRoll, support);
            }
            else
                supportReady = false;
            chain[2].localRotation = Quaternion.AngleAxis(twist / 3, Vector3.right);
            chain[3].localRotation = Quaternion.AngleAxis(2 * twist / 3, Vector3.right);
            palm.rotation = wrist;
            for (int i = 0; i < digits.Length; i++)
            {
                var t = digits[i];
                if (!t)
                    continue;
                var direction = model.TransformDirection(track.V(offset + 10 + i * 3));
                if (direction.sqrMagnitude > .001f)
                    t.rotation = Quaternion.FromToRotation(-t.right, direction) * t.rotation;
            }
            if (release)
            {
                for (int i = 5; i < chain.Length; i++)
                    if (chain[i])
                        applied[i] = chain[i].localRotation;
                Touch(
                    0,
                    .018f,
                    release.TransformPoint(new Vector3(-.019699f, .069124f, -.035486f))
                );
                Touch(
                    3,
                    .015f,
                    release.TransformPoint(new Vector3(-.019383f, .049782f, -.035011f))
                );
                for (int i = 5; i < chain.Length; i++)
                    if (chain[i])
                        chain[i].localRotation = Quaternion.Slerp(
                            applied[i],
                            chain[i].localRotation,
                            seat
                        );
            }
            for (int i = 0; i < chain.Length; i++)
                if (chain[i])
                    applied[i] = chain[i].localRotation;
            posed = true;
        }
    }

    readonly bool thirdPerson;
    readonly Arm left,
        right;
    readonly Transform bow;
    readonly Player player;
    readonly string prefix;
    public Vector3 Shoulders => (left.Shoulder + right.Shoulder) * .5f;

    public BowHands(Player owner, Transform model, bool third)
    {
        thirdPerson = third;
        prefix = third ? "ht_compound_3P_" : "ht_compound_1P_";
        player = owner;
        bow = model;
        var bones = owner.PlayerBones;
        left = new Arm(bones.LeftPalm, "L");
        right = new Arm(bones.RightPalm, "R");
    }

    bool rxTransition,
        fromAimedShot;
    float adsElbow,
        restWeight;
    int restFrame = -1;

    void BlendSupport(bool idle)
    {
        if (!thirdPerson || restFrame == Time.frameCount)
            return;
        restFrame = Time.frameCount;
        restWeight = ready
            ? Mathf.MoveTowards(restWeight, idle ? 1f : 0f, Time.deltaTime * 7f)
            : (idle ? 1f : 0f);
    }

    bool recoveringAim;
    float recoveryBegan = -1f;
    float recoveryWeight = 1f;
    float inspectWeight;

    public void Sample(string action, float time)
    {
        BlendSupport(action == "Idle" || action == "RX8Idle");
        if (!Tracks.TryGetValue(prefix + action, out var source))
            source = Tracks[prefix + "Idle"];
        if (source != data)
        {
            Array.Copy(current, prior, Stride);
            transition = sprinting || action == "SprintLoop" ? .19f : .085f;
            if (rxTransition || action == "RX8Swap")
                transition = .18f;
            recoveringAim =
                !thirdPerson
                && fromAimedShot
                && (
                    action == "Idle"
                    || action == "RX8Idle"
                    || action == "FullBowOn"
                    || action == "RX8FullBowOn"
                );
            if (recoveringAim || (fromAimedShot && !thirdPerson && action == "ChangeClip"))
                transition = .18f;
            if (recoveringAim)
                recoveryBegan = Time.time;
            else if (
                action != "FullBowOn"
                && action != "RX8FullBowOn"
                && action != "Idle"
                && action != "RX8Idle"
            )
                recoveryBegan = -1f;
            fromAimedShot = action.Contains("Aim") && action.Contains("Fire");
            rxTransition = action == "RX8Swap";
            sprinting = action == "SprintLoop";
            began = ready ? Time.time : -1;
            data = source;
        }
        int last = data.Length / Stride - 1;
        inspectWeight =
            !thirdPerson && action == "Inspect"
                ? Mathf.SmoothStep(0, 1, Mathf.Min(time, last / 60f - time) / .24f)
                : 0f;
        float tick = Math.Clamp(time * 60, 0, last);
        int frame = (int)tick;
        a = frame * Stride;
        b = Math.Min(frame + 1, last) * Stride;
        alpha = tick - frame;
        float weight = Mathf.SmoothStep(0, 1, (Time.time - began) / transition);
        // Bring back the draw-hand constraint on the same clock as the release-to-idle take.
        recoveryWeight =
            recoveryBegan < 0 ? 1f : Mathf.SmoothStep(0, 1, (Time.time - recoveryBegan) / .18f);
        for (int i = 0; i < Stride; )
        {
            if (i == 3 || i == 10 || i == 65 || i == 117)
            {
                var rot = RawQ(i);
                if (ready && weight < 1)
                    rot = Quaternion.Slerp(
                        new Quaternion(prior[i], prior[i + 1], prior[i + 2], prior[i + 3]),
                        rot,
                        weight
                    );
                current[i] = rot.x;
                current[i + 1] = rot.y;
                current[i + 2] = rot.z;
                current[i + 3] = rot.w;
                i += 4;
            }
            else
            {
                var p = RawV(i);
                if (ready && weight < 1)
                    p = Vector3.Lerp(new Vector3(prior[i], prior[i + 1], prior[i + 2]), p, weight);
                current[i] = p.x;
                current[i + 1] = p.y;
                current[i + 2] = p.z;
                i += 3;
            }
        }
        ready = true;
    }

    public void Restore()
    {
        left.Restore();
        right.Restore();
    }

    public void Apply(
        bool keepBoth,
        Transform contact,
        Vector3 sightAxis,
        float aim,
        float freeHand = 0,
        float seat = 1
    )
    {
        if (data == null || !bow || !player)
            return;
        adsElbow = thirdPerson || freeHand > 0 ? 0f : Mathf.Clamp01(aim);
        if (keepBoth && recoveryWeight < 1f && freeHand <= 0f)
            seat *= recoveryWeight;
        Restore();
        // Constrain the shared bow frame, not just the hand. This keeps
        // the support palm attached even when the source arm is longer.
        Vector3 Correction(Arm arm, Vector3 target)
        {
            var delta = arm.Limit(target) - target;
            if (aim <= 0 || delta.sqrMagnitude < 1e-10f)
                return delta;
            var parallel = Vector3.Dot(delta, sightAxis);
            if (Mathf.Abs(parallel) < 1e-5f)
                return delta;
            return Vector3.Lerp(
                delta,
                sightAxis * Mathf.Clamp(delta.sqrMagnitude / parallel, -.08f, .08f),
                aim
            );
        }
        if (freeHand > 0)
        {
            bow.position += Correction(right, bow.TransformPoint(V(62)));
            if (freeHand < 1)
            {
                left.Pose(this, 7);
                left.Native(freeHand);
            }
            right.Pose(this, 62, contact, seat);
            return;
        }
        if (keepBoth)
        {
            var before = bow.position;
            // Adjust the shared frame during the rifle-to-bow retarget, never detach a wrist.
            for (int pass = 0; pass < 3; pass++)
            {
                var release = bow.TransformPoint(V(62));
                bow.position += Correction(right, release);
                var support = bow.TransformPoint(V(7));
                bow.position += Correction(left, support);
            }
            bow.position = Vector3.Lerp(before, bow.position, seat);
        }
        if (thirdPerson)
        {
            // Keep the drawing wrist clear of the shoulder singularity. Translate
            // the whole take so the shaft, grip and release retain their contacts.
            var up = player.transform.up;
            var side = Vector3.ProjectOnPlane(right.Shoulder - left.Shoulder, up).normalized;
            var forward = Vector3.Cross(side, up);
            var inward = -.93969262f * side + .34202014f * forward;
            var offset = bow.TransformPoint(V(62)) - right.Shoulder;
            float horizontal = Vector3.ProjectOnPlane(offset, up).magnitude;
            float weight =
                Mathf.SmoothStep(0, 1, (.20f - horizontal) / .095f)
                * Mathf.SmoothStep(0, 1, (Vector3.Dot(offset, up) + .19f) / .13f);
            bow.position +=
                inward * (weight * Mathf.Clamp(.105f - Vector3.Dot(offset, inward), 0, .155f));
        }
        var grip = bow.TransformPoint(V(7));
        if (thirdPerson && restWeight > 0)
            bow.position += left.Limit(grip, restWeight) - grip;
        else
            bow.position += Correction(left, grip);
        left.Pose(this, 7);
        // Remove residual wrist error after twists and inherited bone offsets.
        bow.position += (left.Wrist - bow.TransformPoint(V(7))) * (1 - aim);
        right.Pose(this, 62, contact, seat);
    }

    public bool NockPoint(out Vector3 point) => right.Pinch(out point);

    public Quaternion ArrowRotation => Q(117);
    public Vector3 Shift => V(0);
    public Quaternion Turn => Q(3);
}
