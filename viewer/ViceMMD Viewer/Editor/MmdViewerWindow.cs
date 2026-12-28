using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    public partial class MmdViewerWindow : EditorWindow
    {
        const float ListWidth = 330f, RowHeight = 20f;
        const string DancerPref = "MmdViewer.Dancer", FolderPref = "MmdViewer.Folder", VolumePref = "MmdViewer.Volume", GridPref = "MmdViewer.Grid", FovPref = "MmdViewer.Fov", ControlsPref = "MmdViewer.Controls", HeightPref = "MmdViewer.DanceCamHeight", FollowPref = "MmdViewer.FollowBone";
        static readonly string[] FollowMenu = { "", "Body", "Chest", "Chest", "Head", "Head", "LeftHand", "Left hand", "RightHand", "Right hand", "LeftFoot", "Left foot", "RightFoot", "Right foot" };
        static readonly string[] ControlNames = { "Simple", "Blender", "Substance Painter" };
        static readonly string[] ControlHelp =
        {
            "Drag to turn, Shift+drag to move, scroll to zoom",
            "Middle drag to turn, Shift+middle to move, Ctrl+middle or scroll to zoom",
            "Alt+left to turn, Alt+middle to move, Alt+right or scroll to zoom",
        };
        static readonly string[] Filters = { "All", "Matched", "Check", "No song" };

        static readonly Color Green = new Color(0.35f, 0.85f, 0.4f);
        static readonly Color Yellow = new Color(1f, 0.82f, 0.2f);
        static readonly Color Red = new Color(1f, 0.38f, 0.35f);

        readonly MmdLibrary library = new MmdLibrary();
        List<Dance> shown = new List<Dance>();
        MmdStage stage;
        Dance current;
        AnimationClip clip;
        AudioClip song;
        GameObject dancerPrefab;
        string folder = "Assets", search = "";
        int filter, controls;
        string[] songNames = { "(no song)" };
        GUIStyle stateStyle;
        bool scanned, playing, mute, physBones = true, wholeGroup;
        float time, stepDt;
        double lastTick;
        Vector2 scroll;

        [MenuItem("ViceMMD/Viewer", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<MmdViewerWindow>("ViceMMD");
            w.ShowEmotes(w.showEmotes);
        }

        void OnEnable()
        {
            folder = EditorPrefs.GetString(FolderPref, "Assets");
            MmdAudio.Volume = EditorPrefs.GetFloat(VolumePref, 0.3f);
            controls = Mathf.Clamp(EditorPrefs.GetInt(ControlsPref, 0), 0, ControlNames.Length - 1);
            stage = new MmdStage { showGrid = EditorPrefs.GetBool(GridPref, true), fov = EditorPrefs.GetFloat(FovPref, MmdStage.DefaultFov), danceCameraHeight = EditorPrefs.GetFloat(HeightPref, 0f), FollowName = EditorPrefs.GetString(FollowPref, "") };
            dancerPrefab = LoadDancer();
            stage.SetDancer(dancerPrefab);
            OpenEmotes();
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayMode;
            lastTick = EditorApplication.timeSinceStartup;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Pause();
            CloseEmotes();
            stage?.Dispose();
            stage = null;
        }

        void OnPlayMode(PlayModeStateChange change) => Pause();

        static GameObject LoadDancer()
        {
            var path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(DancerPref, ""));
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        float DanceTime => time - (current?.offset ?? 0f);
        float Total => Mathf.Max(song != null ? song.length : 0f, clip != null ? clip.length + Mathf.Max(0f, current.offset) : 0f, 0.01f);
        bool SongAudible => !mute && song != null && time < song.length;

        void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Min((float)(now - lastTick), 0.1f);
            lastTick = now;
            if (!playing) return;
            time += dt;
            if (SongAudible && MmdAudio.IsPlaying)
            {
                float drift = MmdAudio.Position - time;
                // The song position moves in steps of about 0.02 s, so ease toward it; the same speed at any frame rate.
                time += Mathf.Abs(drift) > 0.15f ? drift : drift * (1f - Mathf.Exp(-4f * dt));
            }
            stepDt += dt;
            if (time >= Total) { time = Total; Pause(); }
            Repaint();
        }

        void Play()
        {
            if (clip == null) return;
            if (time >= Total - 0.05f) time = 0f;
            playing = true;
            lastTick = EditorApplication.timeSinceStartup;
            if (SongAudible) MmdAudio.Play(song, time);
            else MmdAudio.Stop();
        }

        void Pause()
        {
            playing = false;
            MmdAudio.Stop();
        }

        void Seek(float t)
        {
            time = Mathf.Clamp(t, 0f, Total);
            if (playing) Play();
        }

        void Select(Dance d)
        {
            Pause();
            var old = clip;
            current = d;
            time = 0f;
            clip = LoadClip(d);
            stage.SetClip(clip, d.number);
            if (old != null && old != clip && !stage.PartnerClips.Contains(old)) Resources.UnloadAsset(old);
            LoadPartners();
            LoadSong();
        }

        static AnimationClip LoadClip(Dance d) => AssetDatabase.LoadAllAssetsAtPath(d.path).OfType<AnimationClip>().FirstOrDefault(c => c.name == d.name)
                                                  ?? AssetDatabase.LoadAssetAtPath<AnimationClip>(d.path);

        void LoadPartners()
        {
            var had = stage.PartnerClips.ToList();
            var others = wholeGroup && current != null ? library.GroupOf(current).Skip(1).Select(LoadClip).ToList() : new List<AnimationClip>();
            stage.SetPartners(others, dancerPrefab);
            foreach (var c in had) if (c != clip && !others.Contains(c)) Resources.UnloadAsset(c);
        }

        void LoadSong()
        {
            song = current?.song == null ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(current.song.path);
        }

        void Scan()
        {
            Pause();
            current = null;
            clip = null;
            song = null;
            stage.SetClip(null);
            LoadPartners();
            library.Scan(folder);
            songNames = SongNames();
            scanned = true;
            ApplyFilter();
        }

        void ApplyFilter()
        {
            shown = library.dances.Where(d =>
                (filter == 0
                 || filter == 1 && (d.state == MatchState.Good || d.state == MatchState.Confirmed)
                 || filter == 2 && (d.state == MatchState.Check || d.state == MatchState.Guess)
                 || filter == 3 && d.state == MatchState.None)
                && (search.Length == 0
                    || Found(d.name) || Found(d.song?.name) || Found(d.info?.title) || Found(d.info?.artist))).ToList();
        }

        bool Found(string text) => text != null && text.IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0;

        void OnGUI()
        {
            HandleKeys();
            DrawToolbar();
            var body = new Rect(0, EditorStyles.toolbar.fixedHeight, position.width, position.height - EditorStyles.toolbar.fixedHeight);
            DrawList(new Rect(body.x, body.y, ListWidth, body.height));
            float side = showEmotes ? EmotesWidth : 0f;
            var right = new Rect(ListWidth + 1, body.y, body.width - ListWidth - 1 - side, body.height);
            const float panel = 140f;
            DrawStage(new Rect(right.x, right.y, right.width, right.height - panel));
            GUILayout.BeginArea(new Rect(right.x + 8, right.yMax - panel + 6, right.width - 16, panel - 8));
            DrawControls();
            GUILayout.EndArea();
            if (showEmotes) DrawEmotes(new Rect(right.xMax, body.y, side, body.height));
        }

        void HandleKeys()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || EditorGUIUtility.editingTextField || current == null) return;
            if (e.keyCode == KeyCode.Space) { if (playing) Pause(); else Play(); e.Use(); }
            else if (e.keyCode == KeyCode.LeftArrow) { Seek(time - 5f); e.Use(); }
            else if (e.keyCode == KeyCode.RightArrow) { Seek(time + 5f); e.Use(); }
            else if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow)
            {
                int i = shown.IndexOf(current) + (e.keyCode == KeyCode.DownArrow ? 1 : -1);
                if (i >= 0 && i < shown.Count) { Select(shown[i]); ScrollTo(i); }
                e.Use();
            }
        }

        void ScrollTo(int row)
        {
            float view = position.height - 70f, y = row * RowHeight;
            if (y < scroll.y) scroll.y = y;
            else if (y + RowHeight > scroll.y + view) scroll.y = y + RowHeight - view;
        }

        void DrawToolbar()
        {
            using (new GUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Scan", EditorStyles.toolbarButton, GUILayout.Width(50))) { Scan(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(folder, EditorStyles.toolbarDropDown, GUILayout.Width(120))) PickFolder();
                EditorGUI.BeginChangeCheck();
                bool wantEmotes = GUILayout.Toggle(showEmotes, new GUIContent("Wheel + Export", "The dances for the game: the wheel, Export and Send to game, on the right side"), EditorStyles.toolbarButton, GUILayout.Width(96));
                if (EditorGUI.EndChangeCheck()) { ShowEmotes(wantEmotes); GUIUtility.ExitGUI(); }
                GUILayout.Space(4);
                GUILayout.Label("Dancer", GUILayout.Width(46));
                EditorGUI.BeginChangeCheck();
                var picked = (GameObject)EditorGUILayout.ObjectField(dancerPrefab, typeof(GameObject), false, GUILayout.Width(140));
                if (EditorGUI.EndChangeCheck())
                {
                    dancerPrefab = picked;
                    EditorPrefs.SetString(DancerPref, picked == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(picked)));
                    stage.SetDancer(picked);
                    LoadPartners();
                }
                EditorGUI.BeginChangeCheck();
                physBones = GUILayout.Toggle(physBones, "PhysBones", EditorStyles.toolbarButton, GUILayout.Width(74));
                if (EditorGUI.EndChangeCheck()) stage.SetPhysBones(physBones);
                stage.followDancer = GUILayout.Toggle(stage.followDancer, "Follow", EditorStyles.toolbarButton, GUILayout.Width(50));
                int known = System.Array.IndexOf(FollowMenu, stage.FollowName);
                if (GUILayout.Button(new GUIContent(known >= 0 ? FollowMenu[known + 1] : stage.FollowName, "What Follow keeps in the middle"), EditorStyles.toolbarDropDown, GUILayout.Width(72))) ShowFollowMenu();
                EditorGUI.BeginChangeCheck();
                stage.showGrid = GUILayout.Toggle(stage.showGrid, "Grid", EditorStyles.toolbarButton, GUILayout.Width(40));
                if (EditorGUI.EndChangeCheck()) EditorPrefs.SetBool(GridPref, stage.showGrid);
                using (new EditorGUI.DisabledScope(current != null && !stage.HasDanceCamera))
                    stage.useDanceCamera = GUILayout.Toggle(stage.useDanceCamera, new GUIContent("Dance cam", "The original camera of this dance. Turning or zooming the view switches it off."), EditorStyles.toolbarButton, GUILayout.Width(74));
                GUILayout.Space(6);
                if (stage.useDanceCamera && stage.HasDanceCamera)
                {
                    if (GUILayout.Button(new GUIContent("Height", $"{stage.danceCameraHeight * 100f:+0;-0;0} cm. Raises or lowers the dance camera. Click to reset."), EditorStyles.label, GUILayout.Width(46))) SetHeight(0f);
                    EditorGUI.BeginChangeCheck();
                    float height = GUILayout.HorizontalSlider(stage.danceCameraHeight, -0.5f, 0.5f, GUILayout.Width(80));
                    if (EditorGUI.EndChangeCheck()) SetHeight(height);
                }
                else
                {
                    if (GUILayout.Button(new GUIContent("FOV " + Mathf.RoundToInt(stage.fov), "Click to reset"), EditorStyles.label, GUILayout.Width(46))) SetFov(MmdStage.DefaultFov);
                    EditorGUI.BeginChangeCheck();
                    float fov = GUILayout.HorizontalSlider(stage.fov, 10f, 100f, GUILayout.Width(80));
                    if (EditorGUI.EndChangeCheck()) SetFov(fov);
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label(stage.physBones.Status, EditorStyles.miniLabel);
            }
        }

        void ShowFollowMenu()
        {
            var menu = new GenericMenu();
            void Add(string label, string value) => menu.AddItem(new GUIContent(label), stage.FollowName == value, () => SetFollow(value));
            for (int i = 0; i < FollowMenu.Length; i += 2) Add(FollowMenu[i + 1], FollowMenu[i]);
            menu.AddSeparator("");
            foreach (var bone in stage.Bones.Select(b => b.name).Distinct().OrderBy(n => n, System.StringComparer.OrdinalIgnoreCase))
                Add($"Any bone/{char.ToUpperInvariant(bone[0])}/{bone.Replace((char)47, (char)0x2215)}", bone);
            menu.ShowAsContext();
        }

        void SetFollow(string bone)
        {
            stage.FollowName = bone;
            stage.followDancer = true;
            EditorPrefs.SetString(FollowPref, bone);
            Repaint();
        }

        void SetHeight(float height)
        {
            stage.danceCameraHeight = height;
            EditorPrefs.SetFloat(HeightPref, height);
            Repaint();
        }

        void SetFov(float fov)
        {
            stage.fov = fov;
            EditorPrefs.SetFloat(FovPref, fov);
            Repaint();
        }

        // A slash would make a submenu.
        string[] SongNames() => library.songs.Select(s => (s.name + "  " + library.TitleOf(s)).Replace((char)47, (char)0x2215) + "   " + Clock(s.length)).Prepend("(no song)").ToArray();

        void PickFolder()
        {
            var full = EditorUtility.OpenFolderPanel("Folder to scan", folder, "");
            if (string.IsNullOrEmpty(full)) return;
            var relative = FileUtil.GetProjectRelativePath(full.Replace('\\', '/'));
            if (!relative.StartsWith("Assets")) { ShowNotification(new GUIContent("Pick a folder inside Assets")); return; }
            folder = relative;
            EditorPrefs.SetString(FolderPref, folder);
        }

        void DrawList(Rect rect)
        {
            EditorGUI.BeginChangeCheck();
            search = EditorGUI.TextField(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, 18), search, EditorStyles.toolbarSearchField);
            filter = GUI.Toolbar(new Rect(rect.x + 4, rect.y + 26, rect.width - 8, 18), filter, Filters, EditorStyles.miniButton);
            if (EditorGUI.EndChangeCheck()) ApplyFilter();

            var view = new Rect(rect.x, rect.y + 48, rect.width, rect.height - 48);
            if (!scanned)
            {
                GUI.Label(new Rect(view.x + 10, view.y + 10, view.width - 20, 40), "Press Scan to find dances and songs.", EditorStyles.wordWrappedLabel);
                return;
            }
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, view.width - 16, shown.Count * RowHeight));
            int first = Mathf.Max(0, (int)(scroll.y / RowHeight)), last = Mathf.Min(shown.Count, first + (int)(view.height / RowHeight) + 2);
            Dance clicked = null;
            for (int i = first; i < last; i++)
            {
                var d = shown[i];
                var row = new Rect(0, i * RowHeight, view.width - 16, RowHeight);
                if (d == current) EditorGUI.DrawRect(row, new Color(0.24f, 0.45f, 0.75f, 0.6f));
                else if (i % 2 == 1) EditorGUI.DrawRect(row, new Color(0.5f, 0.5f, 0.5f, 0.07f));
                EditorGUI.DrawRect(new Rect(4, row.y + 6, 8, 8), StateColor(d.state));
                GUI.Label(new Rect(16, row.y + 1, 52, 18), new GUIContent(d.name, d.name), EditorStyles.miniLabel);
                GUI.Label(new Rect(70, row.y + 1, 130, 18), string.IsNullOrEmpty(d.info?.title) ? d.name : d.info.title);
                GUI.Label(new Rect(202, row.y + 1, 80, 18), d.info?.artist ?? d.song?.name ?? "no song", EditorStyles.miniLabel);
                GUI.Label(new Rect(284, row.y + 1, 32, 18), Clock(d.length), EditorStyles.miniLabel);
                if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition)) { clicked = d; Event.current.Use(); }
            }
            GUI.EndScrollView();
            if (clicked == null) return;
            GUI.FocusControl(null);
            Select(clicked);
            Play();
        }

        enum Drag { None, Turn, Move, Zoom }

        Drag DragFor(Event e)
        {
            bool left = e.button == 0, right = e.button == 1, middle = e.button == 2;
            switch (controls)
            {
                case 1: return !middle ? Drag.None : e.shift ? Drag.Move : e.control ? Drag.Zoom : Drag.Turn;
                case 2: return !e.alt ? Drag.None : left ? Drag.Turn : middle ? Drag.Move : right ? Drag.Zoom : Drag.None;
                default: return !left ? Drag.None : e.shift ? Drag.Move : Drag.Turn;
            }
        }

        void Navigate(Event e, Rect rect)
        {
            var drag = DragFor(e);
            if (drag == Drag.None) return;
            stage.useDanceCamera = false;
            if (drag == Drag.Zoom) stage.Zoom(1f + (e.delta.y - e.delta.x) * 0.01f, Vector2.zero, rect.height);
            else if (drag == Drag.Move) stage.Pan(e.delta, rect.height);
            else
            {
                stage.yaw += e.delta.x * 0.5f;
                stage.pitch = Mathf.Clamp(stage.pitch + e.delta.y * 0.4f, -89f, 89f);
            }
        }

        void DrawStage(Rect rect)
        {
            var e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDrag) { Navigate(e, rect); e.Use(); Repaint(); }
                else if (e.type == EventType.ScrollWheel) { stage.useDanceCamera = false; stage.Zoom(1f + e.delta.y * 0.04f, e.mousePosition - rect.center, rect.height); e.Use(); Repaint(); }
            }
            if (e.type == EventType.Repaint)
            {
                stage.Pose(DanceTime, stepDt);
                stage.Draw(rect, stepDt);
                stepDt = 0f;
            }
            if (stage.DancerError != null) GUI.Label(new Rect(rect.x + 10, rect.y + 8, rect.width, 20), stage.DancerError);
        }

        void DrawControls()
        {
            if (current == null) { GUILayout.Label(scanned ? Summary() : "", EditorStyles.wordWrappedLabel); return; }
            if (current.info != null)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label(current.info.title, EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                    GUILayout.Label($"{current.info.artist}      Motion: {current.info.motion}   Camera: {current.info.camera}", EditorStyles.miniLabel);
                }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(60))) { if (playing) Pause(); else Play(); }
                EditorGUI.BeginChangeCheck();
                float t = GUILayout.HorizontalSlider(time, 0f, Total, GUILayout.ExpandWidth(true));
                if (EditorGUI.EndChangeCheck()) Seek(t);
                GUILayout.Label(Clock(time) + " / " + Clock(Total), GUILayout.Width(84));
                EditorGUI.BeginChangeCheck();
                mute = GUILayout.Toggle(mute, "Mute", GUILayout.Width(52));
                if (EditorGUI.EndChangeCheck() && playing) Play();
                GUILayout.Label("Volume", GUILayout.Width(48));
                EditorGUI.BeginChangeCheck();
                float volume = GUILayout.HorizontalSlider(MmdAudio.Volume, 0f, 1f, GUILayout.Width(90));
                if (EditorGUI.EndChangeCheck()) { MmdAudio.Volume = volume; EditorPrefs.SetFloat(VolumePref, volume); }
                GUILayout.Label(Mathf.RoundToInt(MmdAudio.Volume * 100f) + "%", GUILayout.Width(36));
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Song", GUILayout.Width(40));
                int index = current.song == null ? 0 : library.songs.IndexOf(current.song) + 1;
                int picked = EditorGUILayout.Popup(index, songNames, GUILayout.Width(220));
                if (picked != index)
                {
                    current.song = picked == 0 ? null : library.songs[picked - 1];
                    current.state = picked == 0 ? MatchState.None : MatchState.Check;
                    library.Save(current);
                    LoadSong();
                    Seek(time);
                }
                GUILayout.Space(10);
                GUILayout.Label("Dance starts at", GUILayout.Width(92));
                EditorGUI.BeginChangeCheck();
                float offset = EditorGUILayout.Slider(current.offset, -30f, 30f);
                if (EditorGUI.EndChangeCheck()) { current.offset = Mathf.Round(offset * 100f) / 100f; library.Save(current); Repaint(); }
                GUILayout.Label("s", GUILayout.Width(12));
            }
            using (new GUILayout.HorizontalScope())
            {
                var style = stateStyle ?? (stateStyle = new GUIStyle(EditorStyles.label) { wordWrap = true });
                style.normal.textColor = StateColor(current.state);
                GUILayout.Label(Explain(current), style);
                GUILayout.FlexibleSpace();
                bool ok = current.state == MatchState.Confirmed;
                using (new EditorGUI.DisabledScope(current.song == null))
                    if (GUILayout.Button(ok ? "Undo confirm" : "This match is right", GUILayout.Width(130)))
                    {
                        current.state = ok ? MatchState.Check : MatchState.Confirmed;
                        library.Save(current);
                    }
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Controls", GUILayout.Width(54));
                EditorGUI.BeginChangeCheck();
                controls = EditorGUILayout.Popup(controls, ControlNames, GUILayout.Width(126));
                if (EditorGUI.EndChangeCheck()) EditorPrefs.SetInt(ControlsPref, controls);
                int people = library.GroupOf(current).Count;
                if (people > 1)
                {
                    EditorGUI.BeginChangeCheck();
                    wholeGroup = GUILayout.Toggle(wholeGroup, new GUIContent($"All {people} dancers", "Shows everyone who dances to this song together"), GUILayout.Width(104));
                    if (EditorGUI.EndChangeCheck()) { LoadPartners(); Repaint(); }
                }
                GUILayout.Label(new GUIContent(ControlHelp[controls], "Space plays and pauses. Left and right skip 5 seconds, up and down change the dance."), EditorStyles.miniLabel);
            }
        }

        string Summary()
        {
            int N(params MatchState[] s) => library.dances.Count(d => s.Contains(d.state));
            return $"{library.dances.Count} dances, {library.songs.Count} songs. Matched {N(MatchState.Good, MatchState.Confirmed)}, to check {N(MatchState.Check, MatchState.Guess)}, no song {N(MatchState.None)}.";
        }

        static string Explain(Dance d)
        {
            var diff = d.song == null ? "" : $"dance is {Mathf.Abs(d.LengthDiff):0.#} s {(d.LengthDiff > 0 ? "longer" : "shorter")} than the song";
            switch (d.state)
            {
                case MatchState.Confirmed: return "Confirmed by you, " + diff;
                case MatchState.Good: return "Same number or name, " + diff;
                case MatchState.Check: return "Please check: " + diff;
                case MatchState.Guess: return "Guess by length only, please check: " + diff;
                default: return "No matching song found, pick one above";
            }
        }

        static Color StateColor(MatchState s)
        {
            return s == MatchState.Good || s == MatchState.Confirmed ? Green : s == MatchState.None ? Red : Yellow;
        }

        static string Clock(float s) => $"{(int)s / 60}:{(int)s % 60:00}";
    }
}
