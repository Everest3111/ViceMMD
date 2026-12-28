using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MmdViewer
{
    // Writes a humanoid dance as a VI Emotes clip (VIAN version 4): each bone's turn away from the T-pose, plus the hips' offset.
    // Clip space is right-handed: x right, y forward, z up.
    public static class MmdVianExport
    {
        const float Fps = 30f;
        const float ReferenceLeg = 0.86f; // the mod scales offsets from this leg length to the character's own

        class Entry
        {
            public string name, alt;
            public int parent = -1, child = -1;
            public uint flags;
            public HumanBodyBones a, b;
            public float blend;
            public HumanBodyBones aim = HumanBodyBones.LastBone;
        }

        static List<Entry> Skeleton(Animator an)
        {
            var list = new List<Entry>();
            int Add(string name, int parent, uint flags, HumanBodyBones a, HumanBodyBones b = HumanBodyBones.LastBone, float blend = 0f, string alt = null)
            {
                list.Add(new Entry { name = name, alt = alt, parent = parent, flags = flags, a = a, b = b, blend = blend });
                return list.Count - 1;
            }
            const HumanBodyBones H = HumanBodyBones.Hips, S = HumanBodyBones.Spine, N = HumanBodyBones.Neck, Hd = HumanBodyBones.Head;
            var C = HumanBodyBones.Chest;
            var U = an.GetBoneTransform(HumanBodyBones.UpperChest) != null ? HumanBodyBones.UpperChest : C;
            int pelvis = Add("SKEL_Pelvis", -1, 4, H);
            int p = Add("SKEL_Spine_Root", -1, 4, H);
            p = Add("SKEL_Spine0", p, 0, H, S, 0.5f);
            p = Add("SKEL_Spine1", p, 0, S);
            p = Add("SKEL_Spine2", p, 0, S, C, 0.5f);
            p = Add("SKEL_Spine3", p, 0, C);
            p = Add("SKEL_Spine4", p, 0, C, U, 0.5f);
            p = Add("SKEL_Spine5", p, 0, U);
            int chest = Add("SKEL_Spine6", p, 0, U);
            p = Add("SKEL_Neck0", chest, 0, N, alt: "SKEL_Neck_1");
            p = Add("SKEL_Neck2", p, 0, N, Hd, 0.5f, "SKEL_Neck_2");
            Add("SKEL_Head", p, 0, Hd);
            foreach (var (s, side) in new[] { ("L", "Left"), ("R", "Right") })
            {
                HumanBodyBones B(string n) => (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + n);
                int clav = Add($"SKEL_{s}_Clavicle", chest, 3, B("Shoulder"));
                int upper = Add($"SKEL_{s}_UpperArm", clav, 3, B("UpperArm"));
                int fore = Add($"SKEL_{s}_Forearm", upper, 3, B("LowerArm"));
                int hand = Add($"SKEL_{s}_Hand", fore, 3, B("Hand"));
                list[clav].child = upper; list[clav].aim = B("UpperArm");
                list[upper].child = fore; list[upper].aim = B("LowerArm");
                list[fore].child = hand; list[fore].aim = B("Hand");
                var fingers = new[] { "Thumb", "Index", "Middle", "Ring", "Little" };
                for (int f = 0; f < 5; f++)
                {
                    int q = hand;
                    if (f > 0) q = Add($"SKEL_{s}_Finger{f}0", q, 2, B("Hand"));
                    for (int j = 0; j < 3; j++)
                    {
                        q = Add($"SKEL_{s}_Finger{f}{(f > 0 ? j + 1 : j)}", q, 2, B(fingers[f] + new[] { "Proximal", "Intermediate", "Distal" }[j]));
                        if (f == 2 && j == 0) { list[hand].child = q; list[hand].aim = B("MiddleProximal"); }
                    }
                }
                int thigh = Add($"SKEL_{s}_Thigh", pelvis, 3, B("UpperLeg"));
                int calf = Add($"SKEL_{s}_Calf", thigh, 3, B("LowerLeg"));
                int foot = Add($"SKEL_{s}_Foot", calf, 3, B("Foot"));
                int toe = Add($"SKEL_{s}_Toe0", foot, 2, B("Toes"));
                list[thigh].child = calf; list[thigh].aim = B("LowerLeg");
                list[calf].child = foot; list[calf].aim = B("Foot");
                list[foot].child = toe; list[foot].aim = B("Toes");
            }
            return list;
        }

        static uint Joaat(string s)
        {
            uint h = 0;
            foreach (char c in s.ToLowerInvariant()) { h += c; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; h += h << 15;
            return h;
        }

        static Vector3 ToClip(Vector3 v) => new Vector3(v.x, v.z, v.y);
        static Quaternion ToClip(Quaternion q) => new Quaternion(-q.x, -q.z, -q.y, q.w);

        public static int Export(AnimationClip clip, GameObject dancerPrefab, string path) => Export(clip, dancerPrefab, path, 0f, false, out _);

        // seconds: how long, 0 for the whole clip; after its end a shorter clip keeps its last pose. fromStart: the dancer begins on
        // their own spot instead of the stage's middle; start is then where that spot is (right, forward, for 0.86 m legs).
        public static int Export(AnimationClip clip, GameObject dancerPrefab, string path, float seconds, bool fromStart, out Vector2 start)
        {
            var go = UnityEngine.Object.Instantiate(dancerPrefab);
            go.hideFlags = HideFlags.HideAndDontSave;
            var graph = PlayableGraph.Create("MMD export");
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var an = go.GetComponentsInChildren<Animator>().First(x => x.isHuman);
                an.runtimeAnimatorController = null;
                an.applyRootMotion = false;
                an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Transform T(HumanBodyBones b) => an.GetBoneTransform(b) ?? (b == HumanBodyBones.LeftToes ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : b == HumanBodyBones.RightToes ? an.GetBoneTransform(HumanBodyBones.RightFoot) : null);

                var entries = Skeleton(an);
                foreach (var e in entries)
                    if (T(e.a) == null) throw new InvalidOperationException("the dancer has no " + e.a);
                var used = entries.SelectMany(e => new[] { e.a, e.b }).Where(b => b != HumanBodyBones.LastBone).Distinct().ToArray();
                var rest = used.ToDictionary(b => b, b => Quaternion.Inverse(T(b).rotation));
                var hipsRest = T(HumanBodyBones.Hips).position;
                float leg = Vector3.Distance(T(HumanBodyBones.LeftUpperLeg).position, T(HumanBodyBones.LeftLowerLeg).position) + Vector3.Distance(T(HumanBodyBones.LeftLowerLeg).position, T(HumanBodyBones.LeftFoot).position);

                using (var w = new BinaryWriter(File.Create(path)))
                {
                    float length = AnimationUtility.GetAnimationClipSettings(clip).stopTime - AnimationUtility.GetAnimationClipSettings(clip).startTime;
                    int frames = Mathf.Max(1, Mathf.FloorToInt((seconds > 0f ? seconds : length) * Fps + 0.01f));
                    w.Write(new[] { 'V', 'I', 'A', 'N' });
                    w.Write(4u); w.Write(Fps); w.Write((uint)frames); w.Write((uint)entries.Count); w.Write(0u); w.Write(0u); w.Write(1u);
                    foreach (float f in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }) w.Write(f);
                    void V(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                    // A dancer without toe bones: flat foot, a bit down from ankle to toes.
                    Vector3 Aim(Entry e) => e.aim == HumanBodyBones.LastBone ? Vector3.zero
                        : an.GetBoneTransform(e.aim) == null ? new Vector3(0f, 0.91f, -0.42f).normalized
                        : ToClip((T(e.aim).position - T(e.a).position).normalized);
                    var aims = entries.Select(Aim).ToArray();
                    foreach (var e in entries)
                    {
                        w.Write(Joaat(e.name)); w.Write(e.alt == null ? 0u : Joaat(e.alt)); w.Write(e.parent); w.Write(e.child); w.Write(e.flags);
                        V(aims[entries.IndexOf(e)]);
                        V(e.name.EndsWith("_Hand") ? Palm(T, e.a == HumanBodyBones.LeftHand ? "Left" : "Right") : Vector3.zero);
                    }

                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var playable = AnimationClipPlayable.Create(graph, clip);
                    playable.SetApplyFootIK(true);
                    AnimationPlayableOutput.Create(graph, "Dance", an).SetSourcePlayable(playable);
                    graph.Play();
                    var offsets = new Vector3[frames];
                    var turns = new Quaternion[frames, entries.Count];
                    for (int i = 0; i < frames; i++)
                    {
                        playable.SetTime(Mathf.Min(i / Fps, length - 0.001f));
                        graph.Evaluate(0f);
                        offsets[i] = ToClip(T(HumanBodyBones.Hips).position - hipsRest) * (ReferenceLeg / leg);
                        for (int k = 0; k < entries.Count; k++)
                        {
                            var e = entries[k];
                            var q = T(e.a).rotation * rest[e.a];
                            if (e.b != HumanBodyBones.LastBone) q = Quaternion.Slerp(q, T(e.b).rotation * rest[e.b], e.blend);
                            turns[i, k] = ToClip(q).normalized;
                        }
                    }
                    start = fromStart ? new Vector2(offsets[0].x, offsets[0].y) : Vector2.zero;
                    for (int i = 0; i < frames; i++) offsets[i] -= (Vector3)start;
                    for (int k = 0; k < entries.Count; k++)
                        if (entries[k].name.EndsWith("_Forearm")) RemoveSpins(turns, k, aims[k]);
                    for (int i = 0; i < frames; i++)
                    {
                        V(offsets[i]);
                        for (int k = 0; k < entries.Count; k++)
                        {
                            var q = turns[i, k];
                            if (i > 0 && Quaternion.Dot(q, turns[i - 1, k]) < 0f) turns[i, k] = q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                            w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
                        }
                    }
                    return frames;
                }
            }
            finally
            {
                graph.Destroy();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // With a straight elbow the forearm can spin half a turn around itself and back within a few frames. Undo the spin in between.
        static void RemoveSpins(Quaternion[,] turns, int k, Vector3 aim)
        {
            const int longest = 15;
            int frames = turns.GetLength(0);
            float Spin(int i)
            {
                Vector3 before = turns[i, k] * aim, after = turns[i + 1, k] * aim;
                if (Vector3.Angle(before, after) > 25f) return 0f;
                var d = turns[i + 1, k] * Quaternion.Inverse(turns[i, k]);
                float angle = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), before), d.w) * Mathf.Rad2Deg;
                angle = Mathf.DeltaAngle(0f, angle);
                return Mathf.Abs(angle) > 110f ? angle : 0f;
            }
            for (int i = 0; i + 1 < frames; i++)
            {
                float spin = Spin(i);
                if (spin == 0f) continue;
                int end = i + 1;
                while (end + 1 < frames && end - i <= longest && Spin(end) == 0f) end++;
                if (end + 1 >= frames || end - i > longest) continue;
                for (int f = i + 1; f <= end; f++) turns[f, k] = Quaternion.AngleAxis(-spin, turns[f, k] * aim) * turns[f, k];
                i = end;
            }
        }

        static Vector3 Palm(Func<HumanBodyBones, Transform> t, string side)
        {
            Vector3 P(string n) => ToClip(t((HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + n)).position);
            return Vector3.Cross(P("IndexProximal") - P("LittleProximal"), P("MiddleProximal") - P("Hand")).normalized;
        }
    }
}
