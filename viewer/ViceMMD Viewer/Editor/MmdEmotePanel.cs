using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    // The Emotes side panel: the wheel, the dances on it, and the export.
    public partial class MmdViewerWindow
    {
        const float EmotesWidth = 316f, EmoteRow = 30f;
        const string EmotesPref = "MmdViewer.ShowExport";

        MmdEmotes emotes;
        MmdWheel wheel;
        bool showEmotes;
        int wheelPage;
        string wheelShown;
        Vector2 emoteScroll;

        int WheelPages => Mathf.Max(1, (emotes.All.Count + MmdWheel.Slots - 1) / MmdWheel.Slots);

        static MmdViewerWindow WithExport()
        {
            Open();
            var w = GetWindow<MmdViewerWindow>();
            if (!w.showEmotes) w.ShowEmotes(true);
            return w;
        }

        [MenuItem("ViceMMD/Wheel and Export", priority = 1)]
        static void MenuWheel() => WithExport();

        [MenuItem("ViceMMD/Export dances", priority = 20)]
        static void MenuExport() => WithExport().ExportEmotes();

        [MenuItem("ViceMMD/Send to game", priority = 21)]
        static void MenuSend() => WithExport().SendEmotes();

        void OpenEmotes()
        {
            emotes = new MmdEmotes();
            wheel = new MmdWheel { visible = false };
            wheel.Picked += slot => PlayEmote(emotes.All[wheelPage * MmdWheel.Slots + slot]);
            wheel.PageTurned += TurnPage;
            rootVisualElement.Add(wheel);
            ShowEmotes(EditorPrefs.GetBool(EmotesPref, true));
        }

        void CloseEmotes()
        {
            wheel?.RemoveFromHierarchy();
            emotes?.ReleaseIcons();
            wheel = null;
            wheelShown = null;
        }

        void ShowEmotes(bool on)
        {
            showEmotes = on;
            EditorPrefs.SetBool(EmotesPref, on);
            minSize = new Vector2(on ? 930 + EmotesWidth : 930, on ? 560 : 480);
            wheel.visible = on;
            if (on) SyncRemoved();
            wheelShown = null;
        }

        // What was removed in the game's F6 menu goes from this list as well.
        void SyncRemoved()
        {
            var gone = emotes.TakeOffRemoved(MmdEmotes.GameFolder);
            if (gone.Count == 0) return;
            wheelShown = null;
            ShowNotification(new GUIContent("Removed in the game: " + string.Join(", ", gone)), 4);
        }

        void OnFocus()
        {
            if (showEmotes && emotes != null) SyncRemoved();
        }

        void TurnPage(int step)
        {
            wheelPage = (wheelPage + step + WheelPages) % WheelPages;
            Repaint();
        }

        Dance DanceOf(Emote e)
        {
            if (!scanned) Scan();
            return library.dances.FirstOrDefault(d => d.Key == e.dance);
        }

        List<Dance> DancersOf(Emote e, Dance d) => e.group ? library.GroupOf(d) : new List<Dance> { d };

        void PlayEmote(Emote e)
        {
            var d = DanceOf(e);
            if (d == null) { ShowNotification(new GUIContent(e.label + " was not found in " + folder)); return; }
            wholeGroup = e.group;
            Select(d);
            Play();
            int row = shown.IndexOf(d);
            if (row >= 0) ScrollTo(row);
            Repaint();
        }

        void RefreshWheel(Rect panel)
        {
            wheel.style.left = panel.x + (panel.width - MmdWheel.Size) / 2f;
            wheel.style.top = panel.y + 6f;
            wheelPage = Mathf.Clamp(wheelPage, 0, WheelPages - 1);
            var on = emotes.All.Skip(wheelPage * MmdWheel.Slots).Take(MmdWheel.Slots).ToList();
            var state = $"{wheelPage}/{WheelPages}/{current?.Key}/{wholeGroup}/" + string.Join("/", on.Select(e => e.id + e.label + emotes.Icon(e)?.GetInstanceID()));
            if (state == wheelShown) return;
            wheelShown = state;
            wheel.Show(on.Select(e => new MmdWheel.Item { label = e.label, icon = emotes.Icon(e), playing = current != null && e.dance == current.Key && e.group == wholeGroup }).ToList(), $"{wheelPage + 1} / {WheelPages}");
        }

        void DrawEmotes(Rect panel)
        {
            EditorGUI.DrawRect(new Rect(panel.x, panel.y, 1f, panel.height), new Color(0f, 0f, 0f, 0.4f));
            if (Event.current.type == EventType.Layout) RefreshWheel(panel);
            float y = panel.y + MmdWheel.Size + 12f;
            GUILayout.BeginArea(new Rect(panel.x + 8f, y, panel.width - 16f, panel.yMax - y - 6f));
            using (new GUILayout.HorizontalScope())
            {
                var mine = emotes.Find(current, wholeGroup);
                int people = wholeGroup && current != null ? library.GroupOf(current).Count : 1;
                bool asGroup = people > 1;
                if (!asGroup) mine = emotes.Find(current, false);
                using (new EditorGUI.DisabledScope(current?.song == null || clip == null || mine != null))
                    if (GUILayout.Button(new GUIContent(asGroup ? $"+ Add all {people} dancers" : "+ Add this dance", current != null && current.song == null ? "Pick a song for it first" : asGroup ? "You dance this one, people near you dance the others" : "Puts the dance you are watching on the wheel, with a picture of this moment"))) AddCurrent(asGroup);
                using (new EditorGUI.DisabledScope(mine == null))
                    if (GUILayout.Button(new GUIContent("New picture", "Makes the wheel picture again from this moment of the dance"), GUILayout.Width(90))) { TakePicture(mine); }
                using (new EditorGUI.DisabledScope(WheelPages < 2))
                {
                    if (GUILayout.Button("<", GUILayout.Width(24))) TurnPage(-1);
                    if (GUILayout.Button(">", GUILayout.Width(24))) TurnPage(1);
                }
            }
            emoteScroll = GUILayout.BeginScrollView(emoteScroll);
            Emote removed = null;
            foreach (var e in emotes.All)
            {
                var row = GUILayoutUtility.GetRect(100f, EmoteRow, GUILayout.ExpandWidth(true));
                if (current != null && e.dance == current.Key) EditorGUI.DrawRect(row, new Color(0.24f, 0.45f, 0.75f, 0.45f));
                var icon = emotes.Icon(e);
                if (icon != null) GUI.DrawTexture(new Rect(row.x + 2f, row.y + 1f, 28f, 28f), icon, ScaleMode.ScaleToFit);
                var typed = EditorGUI.DelayedTextField(new Rect(row.x + 34f, row.y + 6f, row.width - (e.group ? 176f : 150f), 18f), e.label);
                if (typed != e.label && MmdEmotes.CleanLabel(typed).Length > 0) { e.label = MmdEmotes.CleanLabel(typed); emotes.Save(); wheelShown = null; GUIUtility.ExitGUI(); }
                var d = scanned ? library.dances.FirstOrDefault(x => x.Key == e.dance) : null;
                bool done = emotes.Exported(e), ready = emotes.UpToDate(e, d == null ? null : DancersOf(e, d));
                EditorGUI.DrawRect(new Rect(row.xMax - 110f, row.y + 11f, 8f, 8f), ready ? Green : Yellow);
                if (e.group) GUI.Label(new Rect(row.xMax - 138f, row.y + 6f, 26f, 18f), new GUIContent("grp", "A group dance"), EditorStyles.miniLabel);
                GUI.Label(new Rect(row.xMax - 98f, row.y + 6f, 72f, 18f), new GUIContent(ready ? "Exported" : done ? "Changed" : "Not yet", done && !ready ? "The song or its start was changed after the export" : null), EditorStyles.miniLabel);
                if (GUI.Button(new Rect(row.xMax - 24f, row.y + 5f, 20f, 20f), new GUIContent("x", "Takes it off this list. Send to game takes it off there too, also while the game runs. Files stay."), EditorStyles.miniButton)) removed = e;
            }
            if (emotes.All.Count == 0) GUILayout.Label("The wheel is empty. Play a dance and press Add this dance.", EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndScrollView();
            if (removed != null) { emotes.Remove(removed); wheelShown = null; GUIUtility.ExitGUI(); }

            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Export", "Makes the game files in " + emotes.folder + ". The game is not touched."))) { ExportEmotes(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Send to game", MmdEmotes.GameFolder.Length == 0 ? "Copies the exported dances to the game. Choose the game folder first with the ... button" : "Copies the exported dances to " + MmdEmotes.GameFolder))) { SendEmotes(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("...", "Folders"), GUILayout.Width(26))) EmoteFolders();
            }
            GUILayout.EndArea();
        }

        void AddCurrent(bool asGroup)
        {
            var e = emotes.Add(current, asGroup);
            TakePicture(e);
            wheelPage = emotes.All.ToList().IndexOf(e) / MmdWheel.Slots;
        }

        void TakePicture(Emote e)
        {
            stage.Pose(DanceTime, 0f);
            var picture = stage.Picture(512);
            emotes.SetIcon(e, picture);
            DestroyImmediate(picture);
            wheelShown = null;
        }

        void ExportEmotes()
        {
            Pause();
            if (!scanned) Scan();
            var todo = emotes.All.Select(e => (emote: e, dance: DanceOf(e))).Where(x => x.dance == null || !emotes.UpToDate(x.emote, DancersOf(x.emote, x.dance))).ToList();
            var failed = "";
            int made = 0;
            try
            {
                foreach (var (e, d) in todo)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Export", e.label, (made + 0.3f) / todo.Count)) break;
                    try { ExportOne(e, d); made++; }
                    catch (Exception ex) { Debug.LogException(ex); failed += $"\n{e.label}: {ex.Message}"; }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (failed.Length > 0) EditorUtility.DisplayDialog("Export", $"{made} exported. Not exported:{failed}", "OK");
            else ShowNotification(new GUIContent(todo.Count == 0 ? "Everything is already exported" : $"{made} of {todo.Count} exported"));
        }

        void ExportOne(Emote e, Dance d)
        {
            if (d == null) throw new InvalidOperationException("the dance was not found in " + folder);
            if (emotes.Icon(e) == null) throw new InvalidOperationException("it has no picture yet, play it and press New picture");
            emotes.Export(e, DancersOf(e, d), LoadClip, c => { if (c != clip && !stage.PartnerClips.Contains(c)) Resources.UnloadAsset(c); }, dancerPrefab);
        }

        void SendEmotes()
        {
            var game = MmdEmotes.GameFolder;
            var why = MmdEmotes.WhyNotSend(game);
            if (why != null) { EditorUtility.DisplayDialog("Send to game", why, "OK"); return; }
            SyncRemoved();
            int ready = emotes.All.Count(emotes.Exported), waiting = emotes.All.Count - ready;
            if (ready == 0 && emotes.All.Count > 0) { EditorUtility.DisplayDialog("Send to game", "Nothing is exported yet. Press Export first.", "OK"); return; }
            bool running = MmdEmotes.GameRunning;
            var files = emotes.Changed(game, running, out var held);
            var later = held.Count == 0 ? "" : "\n\nChanged dances wait until the game is closed: " + string.Join(", ", held.Select(e => e.label)) + ".";
            if (files.Count == 0 && !emotes.ListChanged(game, held))
            {
                if (held.Count > 0) EditorUtility.DisplayDialog("Send to game", "Nothing new to send." + later, "OK");
                else ShowNotification(new GUIContent("The game already has these dances"));
                return;
            }
            long size = files.Sum(f => new FileInfo(Path.Combine(emotes.folder, f)).Length);
            var text = $"The game's wheel will show {ready} dance{(ready == 1 ? "" : "s")}. {files.Count} files ({size / 1048576f:0} MB) are copied to\n{game}\n\nReplaced files are backed up first."
                + (running ? "\n\nThe game is running: the dances show up a moment after you stop dancing." : "") + later
                + (waiting > 0 ? $"\n\n{waiting} not exported yet and left out." : "");
            if (!EditorUtility.DisplayDialog("Send to game", text, "Send", "Cancel")) return;
            try
            {
                var backup = emotes.Send(game, running);
                EditorUtility.DisplayDialog("Send to game", "Done." + (backup == null ? "" : "\n\nThe replaced files are in\n" + backup), "OK");
            }
            catch (Exception ex) { Debug.LogException(ex); EditorUtility.DisplayDialog("Send to game", "It did not finish: " + ex.Message, "OK"); }
        }

        void EmoteFolders()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Open the export folder"), false, () => { Directory.CreateDirectory(emotes.folder); EditorUtility.OpenWithDefaultApp(emotes.folder); });
            menu.AddItem(new GUIContent("Choose the game folder..."), false, () =>
            {
                var picked = EditorUtility.OpenFolderPanel("The ViceMMD folder in your mods folder", MmdEmotes.GameFolder, "");
                if (!string.IsNullOrEmpty(picked)) MmdEmotes.GameFolder = Path.GetFullPath(picked);
            });
            menu.AddItem(new GUIContent("Choose ffmpeg.exe..."), false, () =>
            {
                var picked = EditorUtility.OpenFilePanel("ffmpeg.exe", MmdEmotes.Ffmpeg.Length == 0 ? "" : Path.GetDirectoryName(MmdEmotes.Ffmpeg), "exe");
                if (!string.IsNullOrEmpty(picked)) MmdEmotes.Ffmpeg = Path.GetFullPath(picked);
            });
            menu.ShowAsContext();
        }
    }
}
