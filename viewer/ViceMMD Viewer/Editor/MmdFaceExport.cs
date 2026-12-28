using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    // Writes a dance's face for ViceMMD: "VFAC", version, fps, frames, channels, then a byte per channel and frame.
    public static class MmdFaceExport
    {
        const float Fps = 30f;

        // Per channel the MMD expressions that count for it, the strongest wins. Keep the order: ViceMMD reads it by place.
        static readonly (string name, string[] shapes)[] Channels =
        {
            ("a", new[] { "\u3042", "\u3042\uFF12", "\u30EF" }), ("i", new[] { "\u3044" }), ("u", new[] { "\u3046" }), ("e", new[] { "\u3048" }), ("o", new[] { "\u304A" }),
            ("blink", new[] { "\u307E\u3070\u305F\u304D" }),
            ("wink left", new[] { "\u30A6\u30A3\u30F3\u30AF", "\u30A6\u30A3\u30F3\u30AF\uFF12" }), ("wink right", new[] { "\u30A6\u30A3\u30F3\u30AF\u53F3", "\uFF73\uFF68\uFF9D\uFF78\uFF12\u53F3" }),
            ("smile", new[] { "\u306B\u3084\u308A", "\u306B\u3063\u3053\u308A", "\u53E3\u89D2\u4E0A\u3052" }), ("happy", new[] { "\u7B11\u3044" }),
            ("angry", new[] { "\u6012\u308A" }), ("sad", new[] { "\u56F0\u308B" }),
        };

        public static int Export(AnimationClip clip, string path, float seconds)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            var curves = Channels.Select(_ => new List<AnimationCurve>()).ToArray();
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!binding.propertyName.StartsWith("blendShape.")) continue;
                int channel = System.Array.FindIndex(Channels, c => MmdFace.Find(binding.propertyName.Substring("blendShape.".Length), c.shapes) != null);
                if (channel >= 0) curves[channel].Add(AnimationUtility.GetEditorCurve(clip, binding));
            }
            int frames = Mathf.Max(1, Mathf.FloorToInt(seconds * Fps + 0.01f)), moving = 0;
            var data = new byte[frames * Channels.Length];
            float length = settings.stopTime - settings.startTime;
            for (int c = 0; c < Channels.Length; c++)
            {
                bool any = false;
                for (int i = 0; i < frames && curves[c].Count > 0; i++)
                {
                    float t = settings.startTime + Mathf.Min(i / Fps, length), v = 0f;
                    foreach (var curve in curves[c]) v = Mathf.Max(v, curve.Evaluate(t));
                    data[i * Channels.Length + c] = (byte)Mathf.RoundToInt(Mathf.Clamp01(v / 100f) * 255f);
                    any |= v > 1f;
                }
                if (any) moving++;
            }
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new[] { 'V', 'F', 'A', 'C' }); w.Write(1u); w.Write(Fps); w.Write((uint)frames); w.Write((uint)Channels.Length); w.Write(data);
            }
            return moving;
        }
    }
}
