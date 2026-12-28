using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Jobs;
using UnityEngine;

namespace MmdViewer
{
    // Runs VRChat's own PhysBone engine outside Play mode, one step per preview frame.
    // Everything goes through reflection so the viewer also compiles in projects without the VRChat SDK.
    public class MmdPhysBones : IDisposable
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type ManagerType = FindType("VRC.Dynamics.PhysBoneManager");
        static readonly Type BoneType = FindType("VRC.Dynamics.VRCPhysBoneBase");

        Component manager;
        MethodInfo schedule;
        FieldInfo inst, realTime, fixedTime;
        readonly List<Component> bones = new List<Component>();

        public int Count => bones.Count;
        public string Status { get; private set; } = "";

        static Type FindType(string name)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
        }

        public void Attach(GameObject dancer)
        {
            Detach();
            if (ManagerType == null || BoneType == null) { Status = "VRChat SDK not found"; return; }
            var found = dancer.GetComponentsInChildren(BoneType, false).Where(c => ((Behaviour)c).enabled).ToList();
            if (found.Count == 0) { Status = "no PhysBones on this dancer"; return; }
            if (Application.isPlaying) { Status = "off in Play mode"; return; }
            try
            {
                inst = ManagerType.GetField("Inst", Any);
                realTime = ManagerType.GetField("realTimeElapsed", Any);
                fixedTime = ManagerType.GetField("fixedTimeElapsed", Any);
                schedule = ManagerType.GetMethod("ScheduleExecutionJob", Any);
                if ((UnityEngine.Object)inst.GetValue(null) != null) { Status = "PhysBones are in use by another tool"; return; }

                var go = new GameObject("MMD Viewer PhysBones") { hideFlags = HideFlags.HideAndDontSave };
                manager = go.AddComponent(ManagerType);
                ManagerType.GetField("IsSDK", Any).SetValue(manager, true);
                inst.SetValue(null, manager);
                ManagerType.GetMethod("Init", Any).Invoke(manager, null);
                foreach (var b in found)
                {
                    Call(b, "InitTransforms", true);
                    Call(b, "Init");
                    bones.Add(b);
                }
                Status = bones.Count + " PhysBones";
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        public void Step(float dt)
        {
            if (manager == null || dt <= 0f) return;
            try
            {
                realTime.SetValue(manager, (float)realTime.GetValue(manager) + dt);
                fixedTime.SetValue(manager, (float)fixedTime.GetValue(manager) + dt);
                ((JobHandle)schedule.Invoke(manager, new object[] { default(JobHandle) })).Complete();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        static void Call(Component c, string method, params object[] args)
        {
            BoneType.GetMethods(Any).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(c, args);
        }

        void Fail(Exception e)
        {
            Debug.LogException((e as TargetInvocationException)?.InnerException ?? e);
            Detach();
            Status = "PhysBones stopped, see Console";
        }

        public void Detach()
        {
            if (manager != null)
            {
                // The SDK's Dispose does not free the chains, only RemoveChains does.
                foreach (var b in bones)
                    if (b != null) ManagerType.GetMethod("RemovePhysBone", Any).Invoke(manager, new object[] { b });
                ManagerType.GetMethod("RemoveChains", Any).Invoke(manager, null);
                foreach (var b in bones)
                    if (b != null) Call(b, "ResetTransformsToRestPosition");
                ManagerType.GetMethod("Dispose", Any).Invoke(manager, null);
                if (ReferenceEquals(inst.GetValue(null), manager)) inst.SetValue(null, null);
                UnityEngine.Object.DestroyImmediate(manager.gameObject);
            }
            manager = null;
            bones.Clear();
            Status = "";
        }

        public void Dispose() => Detach();
    }
}
