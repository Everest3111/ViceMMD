using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    // Adds the face expressions the dancer has under another name than the dance uses.
    // Shapes with the same name (the singing mouth, winks) are already moved by the clip itself.
    public class MmdFace
    {
        // MMD expression -> shape on the dancer. MMD's 笑い is happy closed eyes, so "happy" fits better than a shape called 笑い.
        static readonly Dictionary<string, string> Replacements = new Dictionary<string, string>
        {
            { "まばたき", "blink" }, { "はぅ", "blink" }, { "笑い", "happy" }, { "怒り", "angry" }, { "困る", "sad" },
        };

        static readonly string[] Winks = { "ウィンク", "ウィンク右", "ウィンク２", "ｳｨﾝｸ２右" };

        class Shape
        {
            public int index;
            public float rest;
            public readonly List<AnimationCurve> curves = new List<AnimationCurve>();
        }

        readonly SkinnedMeshRenderer skin;
        readonly Dictionary<string, Shape> shapes = new Dictionary<string, Shape>();
        readonly int[] winks = new int[0];
        readonly int replacedSmile = -1;
        readonly float start;

        public MmdFace(AnimationClip clip, Animator animator)
        {
            skin = animator.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s.sharedMesh != null).OrderByDescending(s => s.sharedMesh.blendShapeCount).FirstOrDefault();
            if (skin == null) return;
            var mesh = skin.sharedMesh;
            start = AnimationUtility.GetAnimationClipSettings(clip).startTime;
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!binding.propertyName.StartsWith("blendShape.")) continue;
                var expression = Find(binding.propertyName.Substring("blendShape.".Length));
                if (expression == null) continue;
                var name = Replacements[expression];
                int index = mesh.GetBlendShapeIndex(name);
                if (index < 0) continue;
                if (!shapes.TryGetValue(name, out var shape)) shapes[name] = shape = new Shape { index = index, rest = skin.GetBlendShapeWeight(index) };
                shape.curves.Add(AnimationUtility.GetEditorCurve(clip, binding));
            }
            winks = Winks.Select(mesh.GetBlendShapeIndex).Where(i => i >= 0).ToArray();
            if (shapes.ContainsKey("happy")) replacedSmile = mesh.GetBlendShapeIndex("笑い");
        }

        // Some clips have lost the names, but keep the CRC of each.
        static string Find(string shape) => Find(shape, Replacements.Keys);

        public static string Find(string shape, IEnumerable<string> names)
        {
            if (!shape.StartsWith("path_0x")) return names.Contains(shape) ? shape : null;
            var hex = new string(shape.Substring(7).TakeWhile(Uri.IsHexDigit).ToArray());
            return uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hash) ? names.FirstOrDefault(n => Crc32(n) == hash) : null;
        }

        static uint Crc32(string text)
        {
            uint crc = 0xffffffff;
            foreach (byte b in Encoding.UTF8.GetBytes(text))
            {
                crc ^= b;
                for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1;
            }
            return ~crc;
        }

        float Weight(string name, float time)
        {
            if (!shapes.TryGetValue(name, out var shape)) return 0f;
            float weight = shape.rest;
            foreach (var curve in shape.curves) weight = Mathf.Max(weight, curve.Evaluate(time + start));
            return Mathf.Clamp(weight, 0f, 100f);
        }

        public void Apply(float time)
        {
            if (shapes.Count == 0) return;
            float happy = Weight("happy", time), closed = happy;
            foreach (int wink in winks) closed = Mathf.Max(closed, skin.GetBlendShapeWeight(wink));
            foreach (var shape in shapes)
            {
                float weight = shape.Key == "happy" ? happy : Weight(shape.Key, time);
                // Two eye-closing shapes at full strength would push the eyelids through the face.
                if (shape.Key == "blink") weight = Mathf.Min(weight, 100f - Mathf.Min(closed, 100f));
                skin.SetBlendShapeWeight(shape.Value.index, weight);
            }
            if (replacedSmile >= 0) skin.SetBlendShapeWeight(replacedSmile, 0f);
        }

        public void Reset()
        {
            if (skin == null) return;
            foreach (var shape in shapes.Values) skin.SetBlendShapeWeight(shape.index, shape.rest);
        }
    }
}
