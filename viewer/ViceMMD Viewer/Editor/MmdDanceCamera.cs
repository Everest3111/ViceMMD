using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    // The camera work that belongs to a dance: a chain of nodes, some moved by their own clip.
    // DanceCameras.json holds the chains by dance number. It is optional.
    public class MmdDanceCamera : IDisposable
    {
        [Serializable]
        public class Node
        {
            public string name;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
            public string clip;
        }

        [Serializable]
        public class Rig
        {
            public int number;
            public Node[] nodes;
        }

        [Serializable]
        class RigFile
        {
            public Rig[] rigs;
        }

        // The rigs are sized for an MMD model with this human scale.
        const float WorldScale = 0.75f;
        const float ModelHumanScale = 0.95f;

        static Rig[] rigs;

        readonly GameObject root;
        readonly Transform lens;
        readonly GameObject[] nodes;
        readonly AnimationClip[] clips;
        readonly float[] starts;
        readonly AnimationCurve fov;

        static Rig[] Rigs
        {
            get
            {
                if (rigs != null) return rigs;
                var guid = AssetDatabase.FindAssets("DanceCameras t:TextAsset").FirstOrDefault();
                var text = guid == null ? null : AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(guid));
                rigs = text == null ? new Rig[0] : JsonUtility.FromJson<RigFile>(text.text).rigs;
                return rigs;
            }
        }

        public static MmdDanceCamera For(int number, float humanScale)
        {
            var rig = number < 0 ? null : Rigs.FirstOrDefault(r => r.number == number);
            if (rig == null) return null;
            var clips = rig.nodes.Select(n => string.IsNullOrEmpty(n.clip) ? null : AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(n.clip))).ToArray();
            return clips.All(c => c == null) ? null : new MmdDanceCamera(rig, clips, WorldScale * humanScale / ModelHumanScale);
        }

        MmdDanceCamera(Rig rig, AnimationClip[] clips, float scale)
        {
            this.clips = clips;
            root = new GameObject("MMD Viewer Camera") { hideFlags = HideFlags.HideAndDontSave };
            root.transform.localScale = Vector3.one * scale;
            nodes = new GameObject[rig.nodes.Length];
            starts = new float[rig.nodes.Length];
            var parent = root.transform;
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = rig.nodes[i];
                nodes[i] = new GameObject(n.name) { hideFlags = HideFlags.HideAndDontSave };
                nodes[i].transform.SetParent(parent, false);
                nodes[i].transform.localPosition = n.position;
                nodes[i].transform.localRotation = n.rotation;
                nodes[i].transform.localScale = n.scale;
                parent = nodes[i].transform;
                if (clips[i] != null) starts[i] = AnimationUtility.GetAnimationClipSettings(clips[i]).startTime;
            }
            lens = parent;
            var last = clips[clips.Length - 1];
            if (last != null) fov = AnimationUtility.GetEditorCurve(last, EditorCurveBinding.FloatCurve("", typeof(Camera), "field of view"));
        }

        public void Apply(Camera camera, float time)
        {
            for (int i = 0; i < nodes.Length - 1; i++)
                if (clips[i] != null) clips[i].SampleAnimation(nodes[i], Mathf.Min(time + starts[i], clips[i].length));
            camera.transform.SetPositionAndRotation(lens.position, lens.rotation);
            if (fov != null) camera.fieldOfView = Mathf.Clamp(fov.Evaluate(time + starts[starts.Length - 1]), 1f, 170f);
        }

        public void Dispose() => UnityEngine.Object.DestroyImmediate(root);
    }
}
