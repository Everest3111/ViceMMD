using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MmdViewer
{
    // Writes a dance's camera for ViceMMD: "VCAM", version, fps, frames, then per frame the position (right, forward, up from
    // the ground under the dancer, for a character with 0.86 m legs), pitch, roll and yaw in degrees, field of view, and 1 on a cut.
    public static class MmdCameraExport
    {
        const float Fps = 30f, ReferenceLeg = 0.86f;

        public static int Export(int number, float seconds, Animator dancer, string path, out int cuts, Vector2 origin = default)
        {
            float leg = Vector3.Distance(dancer.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position, dancer.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position)
                      + Vector3.Distance(dancer.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position, dancer.GetBoneTransform(HumanBodyBones.LeftFoot).position);
            var go = new GameObject("export camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cuts = 0;
            using (var rig = MmdDanceCamera.For(number, dancer.humanScale))
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int frames = Mathf.FloorToInt(seconds * Fps);
                w.Write(new[] { 'V', 'C', 'A', 'M' }); w.Write(1u); w.Write(Fps); w.Write((uint)frames);
                Vector3 lastPos = Vector3.zero; Quaternion lastRot = Quaternion.identity; float lastStep = 0f;
                for (int i = 0; i < frames; i++)
                {
                    rig.Apply(cam, i / Fps);
                    var t = cam.transform;
                    var pos = Clip(t.position) * (ReferenceLeg / leg) - (Vector3)origin;
                    Vector3 f = Clip(t.forward), r = Clip(t.right);
                    float pitch = Mathf.Asin(Mathf.Clamp(f.z, -1f, 1f)), yaw = Mathf.Atan2(-f.x, f.y);
                    var level = new Vector3(Mathf.Cos(yaw), Mathf.Sin(yaw), 0f);
                    float roll = Mathf.Atan2(-Vector3.Dot(r, Vector3.Cross(level, f)), Vector3.Dot(r, level));
                    float step = Vector3.Distance(pos, lastPos), turn = Quaternion.Angle(t.rotation, lastRot);
                    bool cut = i > 0 && (step > 0.35f && step > lastStep * 3f || turn > 20f);
                    if (cut) cuts++;
                    w.Write(pos.x); w.Write(pos.y); w.Write(pos.z);
                    w.Write(pitch * Mathf.Rad2Deg); w.Write(roll * Mathf.Rad2Deg); w.Write(yaw * Mathf.Rad2Deg);
                    w.Write(cam.fieldOfView); w.Write(cut ? 1f : 0f);
                    lastPos = pos; lastRot = t.rotation; lastStep = cut ? 0f : step;
                }
                Object.DestroyImmediate(go);
                return frames;
            }
        }

        static Vector3 Clip(Vector3 v) => new Vector3(v.x, v.z, v.y);
    }
}
