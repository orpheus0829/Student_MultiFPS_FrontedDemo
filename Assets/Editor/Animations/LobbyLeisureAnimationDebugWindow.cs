using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public sealed class LobbyLeisureAnimationDebugWindow : EditorWindow
{
    private const string ControllerPath = "Assets/Resource/Animations/Leisure/PlayerLeisure.controller";
    internal const string Folder = "Assets/Resource/Animations/Leisure/MovementAnimsetPro";
    private readonly string[] categories = { "Walk", "Run", "Start", "Stop", "Pivot", "Idle" };
    private readonly Dictionary<string, string[]> choices = new Dictionary<string, string[]>();
    private readonly Dictionary<string, int> selected = new Dictionary<string, int>();
    private Vector2 scroll;
    [MenuItem("工具/Gun Demo/休闲大厅动作调试")]
    private static void Open() => GetWindow<LobbyLeisureAnimationDebugWindow>("休闲大厅动作");
    private void OnEnable() => RefreshChoices();
    private void OnGUI()
    {
        EditorGUILayout.HelpBox("MovementAnimsetPro 临时动作登记工具。选择动作后应用到现有控制器，Controller GUID 不变。", MessageType.Info);
        if (GUILayout.Button("刷新动作变种")) RefreshChoices();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (string category in categories)
        {
            string[] options = choices.TryGetValue(category, out var found) ? found : Array.Empty<string>();
            if (options.Length == 0) { EditorGUILayout.LabelField(category, "未找到"); continue; }
            int index = Mathf.Clamp(selected.ContainsKey(category) ? selected[category] : 0, 0, options.Length - 1);
            selected[category] = EditorGUILayout.Popup(category, index, options);
        }
        EditorGUILayout.EndScrollView();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("随机一套")) foreach (string category in categories) if (choices.ContainsKey(category) && choices[category].Length > 0) selected[category] = UnityEngine.Random.Range(0, choices[category].Length);
            if (GUILayout.Button("应用到 Controller")) ApplySelection();
        }
    }
    private void RefreshChoices()
    {
        choices["Walk"] = FindClips("WalkFwdLoop", "WalkBwdLoop", "StrafeLeftLoop", "StrafeRightLoop");
        choices["Run"] = FindClips("RunFwdLoop", "RunBwdLoop", "RunLtLoop", "RunRtLoop");
        choices["Start"] = FindClips("WalkFwdStart", "WalkBwdStart", "StrafeLeftStart", "StrafeRightStart");
        choices["Stop"] = FindClips("WalkFwdStop_LU", "WalkBwdStop_LU", "StrafeLeftStop_LU", "StrafeRightStop_LU");
        choices["Pivot"] = FindClips("TurnLt90_Loop", "TurnRt90_Loop", "TurnLt180", "TurnRt180");
        choices["Idle"] = FindClips("Idle", "Idle2", "Idle3", "Idle4", "Idle5", "Idle6");
        foreach (string category in categories) if (!selected.ContainsKey(category)) selected[category] = 0;
        Repaint();
    }
    private string[] FindClips(params string[] names) { var result = new List<string>(); foreach (string name in names) if (LoadClip(name) != null) result.Add(name); return result.ToArray(); }
    private void ApplySelection()
    {
        string Get(string c, string fallback) => !choices.ContainsKey(c) || choices[c].Length == 0 ? fallback : choices[c][Mathf.Clamp(selected[c], 0, choices[c].Length - 1)];
        LeisureControllerBuilder.Build(ControllerPath, Get("Walk", "WalkFwdLoop"), Get("Run", "RunFwdLoop"), Get("Start", "WalkFwdStart"), Get("Stop", "WalkFwdStop_LU"), Get("Pivot", "TurnRt90_Loop"), Get("Idle", "Idle"));
        AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
        EditorUtility.DisplayDialog("休闲动作", "已应用 MovementAnimsetPro 动作。", "确定");
    }
    public static AnimationClip LoadClip(string clipName)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Folder }))
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                if (asset is AnimationClip clip && clip.name == clipName && !clip.name.StartsWith("__preview__")) return clip;
        return null;
    }
}

public static class LeisureControllerBuilder
{
    public static void Build(string path, string walkName, string runName, string startName, string stopName, string pivotName, string idleName)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path); if (!controller) return;
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState state in machine.states) machine.RemoveState(state.state);
        AnimationClip idle = LobbyLeisureAnimationDebugWindow.LoadClip(idleName) ?? LobbyLeisureAnimationDebugWindow.LoadClip("Idle");
        AnimationClip walk = LobbyLeisureAnimationDebugWindow.LoadClip(walkName), run = LobbyLeisureAnimationDebugWindow.LoadClip(runName), start = LobbyLeisureAnimationDebugWindow.LoadClip(startName), stop = LobbyLeisureAnimationDebugWindow.LoadClip(stopName), pivot = LobbyLeisureAnimationDebugWindow.LoadClip(pivotName);
        AnimationClip runStart = LobbyLeisureAnimationDebugWindow.LoadClip("RunFwdStart"), runStop = LobbyLeisureAnimationDebugWindow.LoadClip("RunFwdStop_LU");
        if (!idle || !walk || !run) return;
        Ensure(controller, "MoveX", AnimatorControllerParameterType.Float); Ensure(controller, "MoveY", AnimatorControllerParameterType.Float); Ensure(controller, "Speed", AnimatorControllerParameterType.Float); Ensure(controller, "Sprinting", AnimatorControllerParameterType.Bool);
        AnimatorState idleState = machine.AddState("Idle", new Vector3(250, 100)); idleState.motion = idle;
        AnimatorState locomotion = machine.AddState("Locomotion", new Vector3(520, 100)); locomotion.motion = MakeTree(controller, walk, run);
        AnimatorState walkStart = AddMotion(machine, "WalkStart", start, locomotion, new Vector3(250, 260)); AnimatorState walkStop = AddMotion(machine, "WalkStop", stop, idleState, new Vector3(520, 260)); AddMotion(machine, "WalkPivot", pivot, locomotion, new Vector3(780, 260));
        AnimatorState runStartState = AddMotion(machine, "RunStart", runStart ?? start, locomotion, new Vector3(250, 420)); AnimatorState runStopState = AddMotion(machine, "RunStop", runStop ?? stop, idleState, new Vector3(520, 420));
        TuneStopTransition(walkStop); TuneStopTransition(runStopState);
        AddSpeedInterrupt(walkStart, locomotion, true); AddSpeedInterrupt(walkStop, locomotion, true); AddSpeedInterrupt(runStartState, locomotion, true); AddSpeedInterrupt(runStopState, locomotion, true);
        Transition(idleState, locomotion, AnimatorConditionMode.Greater); Transition(locomotion, idleState, AnimatorConditionMode.Less); machine.defaultState = idleState; EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
    }
    private static BlendTree MakeTree(AnimatorController controller, AnimationClip walk, AnimationClip run)
    {
        BlendTree wt = new BlendTree { name = "WalkDirections", blendType = BlendTreeType.FreeformCartesian2D, blendParameter = "MoveX", blendParameterY = "MoveY", useAutomaticThresholds = false }; AssetDatabase.AddObjectToAsset(wt, controller); Directional(wt, walk, "WalkBwdLoop", "StrafeLeftLoop", "StrafeRightLoop");
        BlendTree rt = new BlendTree { name = "RunDirections", blendType = BlendTreeType.FreeformCartesian2D, blendParameter = "MoveX", blendParameterY = "MoveY", useAutomaticThresholds = false }; AssetDatabase.AddObjectToAsset(rt, controller); Directional(rt, run, "RunBwdLoop", "RunLtLoop", "RunRtLoop");
        BlendTree outer = new BlendTree { name = "Locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false }; AssetDatabase.AddObjectToAsset(outer, controller); outer.AddChild(wt, 2.4f); outer.AddChild(rt, 4.8f); return outer;
    }
    private static void Directional(BlendTree tree, AnimationClip forward, string back, string left, string right) { tree.AddChild(forward, new Vector2(0, 1)); tree.AddChild(LobbyLeisureAnimationDebugWindow.LoadClip(back) ?? forward, new Vector2(0, -1)); tree.AddChild(LobbyLeisureAnimationDebugWindow.LoadClip(left) ?? forward, new Vector2(-1, 0)); tree.AddChild(LobbyLeisureAnimationDebugWindow.LoadClip(right) ?? forward, new Vector2(1, 0)); }
    private static void TuneStopTransition(AnimatorState state) { if (state == null || state.transitions.Length == 0) return; AnimatorStateTransition t = state.transitions[0]; t.exitTime = 0.94f; t.duration = 0.48f; t.interruptionSource = TransitionInterruptionSource.SourceThenDestination; }
    private static AnimatorState AddMotion(AnimatorStateMachine m, string n, AnimationClip c, AnimatorState target, Vector3 p) { if (!c) return null; AnimatorState s = m.AddState(n, p); s.motion = c; AnimatorStateTransition t = s.AddTransition(target); t.hasExitTime = true; t.exitTime = 0.85f; t.duration = 0.24f; t.interruptionSource = TransitionInterruptionSource.SourceThenDestination; return s; }
    private static void AddSpeedInterrupt(AnimatorState source, AnimatorState target, bool moving) { if (!source) return; AnimatorStateTransition t = source.AddTransition(target); t.hasExitTime = false; t.duration = 0.12f; t.interruptionSource = TransitionInterruptionSource.SourceThenDestination; t.AddCondition(moving ? AnimatorConditionMode.Greater : AnimatorConditionMode.Less, 0.1f, "Speed"); }
    private static void Transition(AnimatorState a, AnimatorState b, AnimatorConditionMode mode) { AnimatorStateTransition t = a.AddTransition(b); t.hasExitTime = false; t.duration = 0.28f; t.AddCondition(mode, 0.1f, "Speed"); }
    private static void Ensure(AnimatorController c, string n, AnimatorControllerParameterType t) { foreach (var p in c.parameters) if (p.name == n) return; c.AddParameter(n, t); }
}
