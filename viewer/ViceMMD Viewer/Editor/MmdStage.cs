using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MmdViewer
{
    // The little 3D stage: one dancer, one clip, a floor grid and an orbit camera.
    public class MmdStage : IDisposable
    {
        readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        readonly Mesh grid;
        readonly Material gridMaterial;
        public readonly MmdPhysBones physBones = new MmdPhysBones();

        GameObject dancer;
        Animator animator;
        AnimationClip clip;
        PlayableGraph graph;
        AnimationClipPlayable playable;
        double lastTime = double.NaN;
        bool usePhysBones = true;

        public const float DefaultFov = 30f;
        public float fov = DefaultFov;
        MmdDanceCamera danceCamera;
        MmdFace face;
        int danceNumber = -1;
        float poseTime;

        class Partner
        {
            public GameObject body;
            public PlayableGraph graph;
            public AnimationClipPlayable playable;
            public AnimationClip clip;
            public MmdFace face;
        }

        readonly List<Partner> partners = new List<Partner>();
        public int Partners => partners.Count;
        public IEnumerable<AnimationClip> PartnerClips => partners.Select(p => p.clip);
        public IEnumerable<Transform> PartnerHips => partners.Select(p => p.body.GetComponentsInChildren<Animator>().First(a => a.isHuman).GetBoneTransform(HumanBodyBones.Hips));

        public bool useDanceCamera;
        public float danceCameraHeight;
        public bool HasDanceCamera => danceCamera != null;
        bool ThroughDanceCamera => useDanceCamera && danceCamera != null;
        public bool showGrid = true;
        public bool followDancer = true;
        string followName = "";
        Transform followBone;
        bool settle = true, followedBefore;

        // Empty follows the whole body at hip height; otherwise a humanoid bone name such as Head, or any bone of the dancer.
        public string FollowName
        {
            get => followName;
            set { followName = value ?? ""; FindFollowBone(); settle = true; }
        }

        void FindFollowBone()
        {
            followBone = null;
            if (animator == null || followName.Length == 0) return;
            if (Enum.TryParse(followName, out HumanBodyBones bone) && bone != HumanBodyBones.LastBone) followBone = animator.GetBoneTransform(bone);
            if (followBone == null) followBone = Bones.FirstOrDefault(b => b.name == followName);
        }

        public IEnumerable<Transform> Bones => animator == null
            ? Enumerable.Empty<Transform>()
            : animator.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.bones).Where(b => b != null).Distinct();
        public float yaw = 180f, pitch = 8f, distance = 4.5f;
        Vector3 focus = new Vector3(0f, 0.8f, 0f);
        float hipHeight = 0.8f;

        public string DancerError { get; private set; } = "Pick a dancer";
        public bool HasDancer => animator != null;
        public Animator Animator => animator;

        public MmdStage()
        {
            preview.camera.fieldOfView = fov;
            preview.camera.nearClipPlane = 0.05f;
            preview.camera.farClipPlane = 200f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.13f, 0.14f, 0.17f);
            preview.lights[0].intensity = 1.1f;
            preview.lights[0].transform.rotation = Quaternion.Euler(35f, 150f, 0f);
            preview.lights[1].intensity = 0.6f;
            preview.lights[1].transform.rotation = Quaternion.Euler(20f, -60f, 0f);
            preview.ambientColor = new Color(0.45f, 0.45f, 0.5f);
            gridMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            grid = BuildGrid(6);
        }

        static Mesh BuildGrid(int half)
        {
            var points = new List<Vector3>();
            var colors = new List<Color>();
            for (int i = -half; i <= half; i++)
            {
                points.Add(new Vector3(i, 0, -half)); points.Add(new Vector3(i, 0, half));
                points.Add(new Vector3(-half, 0, i)); points.Add(new Vector3(half, 0, i));
                var c = i == 0 ? new Color(0.55f, 0.6f, 0.7f) : new Color(0.27f, 0.29f, 0.34f);
                for (int k = 0; k < 4; k++) colors.Add(c);
            }
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetIndices(Enumerable.Range(0, points.Count).ToArray(), MeshTopology.Lines, 0);
            return mesh;
        }

        public void SetDancer(GameObject prefab)
        {
            StopGraph();
            physBones.Detach();
            if (dancer != null) UnityEngine.Object.DestroyImmediate(dancer);
            dancer = null;
            animator = null;
            if (prefab == null) { DancerError = "Pick a dancer"; return; }

            dancer = preview.InstantiatePrefabInScene(prefab);
            dancer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var found = dancer.GetComponentsInChildren<Animator>().FirstOrDefault(a => a.isHuman);
            if (found == null) { DancerError = prefab.name + " has no humanoid rig"; return; }
            foreach (var skin in dancer.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.updateWhenOffscreen = true;
                // Without this the mesh keeps the limb pose of the previous render when the animator moves the bones.
                skin.forceMatrixRecalculationPerRender = true;
            }
            animator = found;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            hipHeight = animator.GetBoneTransform(HumanBodyBones.Hips).position.y;
            focus = new Vector3(0f, hipHeight, 0f);
            DancerError = null;
            LoadDanceCamera();
            FindFollowBone();
            StartGraph();
            AttachPhysBones();
        }

        public void SetClip(AnimationClip newClip, int number = -1)
        {
            StopGraph();
            clip = newClip;
            settle = true;
            danceNumber = number;
            LoadDanceCamera();
            StartGraph();
        }

        // The others of a group dance; they have no PhysBones.
        public void SetPartners(IEnumerable<AnimationClip> clips, GameObject prefab)
        {
            foreach (var p in partners)
            {
                if (p.graph.IsValid()) p.graph.Destroy();
                UnityEngine.Object.DestroyImmediate(p.body);
            }
            partners.Clear();
            if (prefab == null || animator == null) return;
            foreach (var c in clips)
            {
                var body = preview.InstantiatePrefabInScene(prefab);
                body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var an = body.GetComponentsInChildren<Animator>().First(a => a.isHuman);
                foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>()) { skin.updateWhenOffscreen = true; skin.forceMatrixRecalculationPerRender = true; }
                an.runtimeAnimatorController = null;
                an.applyRootMotion = false;
                an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var p = new Partner { body = body, clip = c, graph = PlayableGraph.Create("MMD Viewer partner") };
                p.graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                p.playable = AnimationClipPlayable.Create(p.graph, c);
                p.playable.SetApplyFootIK(true);
                AnimationPlayableOutput.Create(p.graph, "Dance", an).SetSourcePlayable(p.playable);
                p.graph.Play();
                p.face = new MmdFace(c, an);
                partners.Add(p);
            }
            lastTime = double.NaN;
        }

        void LoadDanceCamera()
        {
            danceCamera?.Dispose();
            danceCamera = clip == null || animator == null ? null : MmdDanceCamera.For(danceNumber, animator.humanScale);
        }

        public void SetPhysBones(bool on)
        {
            if (usePhysBones == on) return;
            usePhysBones = on;
            AttachPhysBones();
        }

        void AttachPhysBones()
        {
            if (usePhysBones && dancer != null) physBones.Attach(dancer);
            else physBones.Detach();
        }

        void StartGraph()
        {
            lastTime = double.NaN;
            if (clip == null || animator == null) return;
            graph = PlayableGraph.Create("MMD Viewer");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(true);
            AnimationPlayableOutput.Create(graph, "Dance", animator).SetSourcePlayable(playable);
            graph.Play();
            face = new MmdFace(clip, animator);
        }

        void StopGraph()
        {
            if (graph.IsValid()) graph.Destroy();
            if (dancer != null) face?.Reset();
            face = null;
        }

        public void Pose(float time, float dt)
        {
            if (!graph.IsValid() || animator == null) return;
            time = Mathf.Clamp(time, 0f, clip.length);
            poseTime = time;
            bool jumped = double.IsNaN(lastTime) || Math.Abs(time - lastTime) > 0.5;
            Sample(time);
            if (jumped)
            {
                settle = true;
                AttachPhysBones();
                Sample(time);
                for (int i = 0; i < 30; i++) physBones.Step(1f / 60f);
            }
            else
            {
                physBones.Step(dt);
            }
            lastTime = time;
        }

        void Sample(float time)
        {
            playable.SetTime(time);
            graph.Evaluate(0f);
            face.Apply(time);
            foreach (var p in partners)
            {
                float t = Mathf.Min(time, p.clip.length - 0.001f);
                p.playable.SetTime(t);
                p.graph.Evaluate(0f);
                p.face.Apply(t);
            }
        }

        // Moves the view so the scene stays under the mouse; following would pull it straight back.
        public void Pan(Vector2 pixels, float viewHeight)
        {
            followDancer = false;
            focus -= OnFocusPlane(pixels, viewHeight);
        }

        // Without Follow, the spot under the cursor stays under it; with Follow, the dancer stays centred.
        public void Zoom(float factor, Vector2 cursorFromCentre, float viewHeight)
        {
            float before = distance;
            var underCursor = OnFocusPlane(cursorFromCentre, viewHeight);
            distance = Mathf.Clamp(distance * factor, 1f, 20f);
            if (!followDancer) focus += underCursor * (1f - distance / before);
        }

        Vector3 OnFocusPlane(Vector2 pixels, float viewHeight)
        {
            float metresPerPixel = 2f * distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / viewHeight;
            return Quaternion.Euler(pitch, yaw, 0f) * new Vector3(pixels.x, -pixels.y, 0f) * metresPerPixel;
        }

        void PlaceCamera(float dt)
        {
            if (ThroughDanceCamera)
            {
                danceCamera.Apply(preview.camera, poseTime);
                preview.camera.transform.position += Vector3.up * danceCameraHeight;
                return;
            }
            preview.camera.fieldOfView = fov;
            // The view eases after the dancer while the dance runs. Standing still it must not move at all: every redraw, such as one
            // for a mouse move, would bring it a bit nearer. After a jump it goes there at once.
            settle |= followDancer && !followedBefore;
            followedBefore = followDancer;
            if (followDancer && animator != null && (dt > 0f || settle))
            {
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
                var target = followBone != null ? followBone.position : new Vector3(hips.x, hipHeight, hips.z);
                // Calm for small moves, quick to catch up with a fast hand or tail.
                float speed = followBone != null ? 8f + 80f * Vector3.Distance(focus, target) : 4f;
                focus = Vector3.Lerp(focus, target, settle ? 1f : 1f - Mathf.Exp(-speed * dt));
                settle = false;
            }
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            preview.camera.transform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
        }

        void DrawScene()
        {
            if (showGrid) preview.DrawMesh(grid, Matrix4x4.identity, gridMaterial, 0);
            preview.Render(false);
        }

        public void Draw(Rect rect, float dt)
        {
            if (Event.current.type != EventType.Repaint || rect.width < 8 || rect.height < 8) return;
            PlaceCamera(dt);
            preview.BeginPreview(rect, GUIStyle.none);
            DrawScene();
            GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }

        public Texture2D Snapshot(int width, int height)
        {
            PlaceCamera(100f);
            preview.BeginStaticPreview(new Rect(0, 0, width, height));
            DrawScene();
            return preview.EndStaticPreview();
        }

        // The dancer from the front on a clear background: rendered on black and on white, the difference gives the transparency.
        public Texture2D Picture(int size)
        {
            var keep = (showGrid, useDanceCamera, followDancer, followBone, focus, yaw, pitch, distance, fov, back: preview.camera.backgroundColor);
            bool oldSettle = settle, oldFollowed = followedBefore;
            showGrid = useDanceCamera = false;
            foreach (var p in partners) p.body.SetActive(false);
            followDancer = true;
            followBone = null;
            yaw = 180f; pitch = 4f; distance = 4.1f; fov = DefaultFov;
            preview.camera.backgroundColor = Color.black;
            var onBlack = Snapshot(size, size);
            preview.camera.backgroundColor = Color.white;
            var onWhite = Snapshot(size, size);
            (showGrid, useDanceCamera, followDancer, followBone, focus, yaw, pitch, distance, fov, _) = keep;
            (settle, followedBefore) = (oldSettle, oldFollowed);
            preview.camera.backgroundColor = keep.back;
            foreach (var p in partners) p.body.SetActive(true);

            Color[] a = onBlack.GetPixels(), b = onWhite.GetPixels();
            for (int i = 0; i < a.Length; i++)
            {
                float alpha = Mathf.Clamp01(1f - (b[i].g - a[i].g));
                a[i] = alpha < 0.01f ? Color.clear : new Color(a[i].r / alpha, a[i].g / alpha, a[i].b / alpha, alpha);
            }
            UnityEngine.Object.DestroyImmediate(onBlack);
            UnityEngine.Object.DestroyImmediate(onWhite);
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            picture.SetPixels(a);
            picture.Apply();
            return picture;
        }

        public void Dispose()
        {
            SetPartners(new AnimationClip[0], null);
            StopGraph();
            danceCamera?.Dispose();
            physBones.Dispose();
            if (dancer != null) UnityEngine.Object.DestroyImmediate(dancer);
            UnityEngine.Object.DestroyImmediate(grid);
            UnityEngine.Object.DestroyImmediate(gridMaterial);
            preview.Cleanup();
        }
    }
}
