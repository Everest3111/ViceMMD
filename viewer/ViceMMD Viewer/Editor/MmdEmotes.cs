using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    [Serializable]
    public class Emote
    {
        public string dance, id, label;
        public bool group; // with everyone of this song
        public string places = ""; // the other dancers, as they stand on the game's list
        public bool sent; // the game has had it on its list
        public string made = ""; // what the exported files were made from; empty means not exported
    }

    [Serializable]
    class EmoteFile
    {
        public List<Emote> emotes = new List<Emote>();
    }

    // The dances picked for the ViceMMD wheel, their exported files, and the copy into the game's mod folder.
    public class MmdEmotes
    {
        const string SavePath = "ProjectSettings/MmdViewerEmotes.json", ListName = "own_emotes.txt";
        const string FfmpegPref = "MmdViewer.Ffmpeg", GamePref = "MmdViewer.GameFolder";
        const float Loudness = -9.5f; // LUFS, as loud as the mod's own songs

        public readonly string folder;
        readonly string savePath;
        readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        List<Emote> emotes = new List<Emote>();

        public MmdEmotes(string folder = null, string savePath = null)
        {
            this.folder = Path.GetFullPath(folder ?? "EmoteExport");
            this.savePath = savePath ?? SavePath;
            if (File.Exists(this.savePath)) emotes = (JsonUtility.FromJson<EmoteFile>(File.ReadAllText(this.savePath)) ?? new EmoteFile()).emotes;
            Sort();
        }

        public static string Ffmpeg
        {
            get
            {
                var set = EditorPrefs.GetString(FfmpegPref, "");
                return set.Length > 0 ? set : FfmpegOnPath();
            }
            set => EditorPrefs.SetString(FfmpegPref, value);
        }

        public static string GameFolder
        {
            get => EditorPrefs.GetString(GamePref, "");
            set => EditorPrefs.SetString(GamePref, value);
        }

        // Empty when there is none.
        static string FfmpegOnPath() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(d => d.Trim(' ', '"')).Where(d => d.Length > 0 && d.IndexOfAny(Path.GetInvalidPathChars()) < 0)
            .Select(d => Path.Combine(d, "ffmpeg.exe")).FirstOrDefault(File.Exists) ?? "";

        public IReadOnlyList<Emote> All => emotes;
        public Emote Find(Dance d, bool group) => d == null ? null : emotes.FirstOrDefault(e => e.dance == d.Key && e.group == group);

        // The game's wheel is alphabetical, so this list is too.
        void Sort() => emotes = emotes.OrderBy(e => e.label, StringComparer.OrdinalIgnoreCase).ToList();

        public void Save()
        {
            Sort();
            File.WriteAllText(savePath, JsonUtility.ToJson(new EmoteFile { emotes = emotes }, true));
        }

        public Emote Add(Dance d, bool group = false)
        {
            var label = LabelFor(d);
            for (int n = 2; emotes.Any(e => string.Equals(e.label, label, StringComparison.OrdinalIgnoreCase)); n++) label = LabelFor(d) + " " + n;
            var id = IdFor(label, d.number);
            for (int n = 2; emotes.Any(e => e.id == id); n++) id = IdFor(label, d.number) + "_" + n;
            var emote = new Emote { dance = d.Key, id = id, label = label, group = group };
            emotes.Add(emote);
            Save();
            return emote;
        }

        // Exported files stay on disk; the game only lists what is in the list.
        public void Remove(Emote e)
        {
            emotes.Remove(e);
            DropIcon(e);
            Save();
        }

        // The game's font is not known to have Korean or Japanese letters, so the name starts without them. It can be edited.
        public static string LabelFor(Dance d)
        {
            var title = Regex.Replace(d.info?.title ?? d.name, "[\u2018\u2019]", "'");
            var plain = Regex.Replace(title, @"[^\x20-\x7E\u00C0-\u017F]", "");
            plain = Regex.Replace(Regex.Replace(plain, @"\(\s*\)", ""), @"\s+", " ").Trim();
            plain = Regex.Replace(plain, @"^\(([^()]+)\)$", "$1");
            return Regex.IsMatch(plain, "[A-Za-z0-9]") ? plain : "Dance " + (d.number >= 0 ? d.number.ToString() : d.name);
        }

        static string IdFor(string label, int number)
        {
            var id = Regex.Replace(label.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
            return id.Length > 0 ? id : "dance_" + Mathf.Max(0, number);
        }

        public static string CleanLabel(string label) => Regex.Replace(label, @"[\t\r\n]", " ").Trim();

        // ---- icons ----

        string IconPath(Emote e) => Path.Combine(folder, "rdr", e.id, "icon.png");

        public Texture2D Icon(Emote e)
        {
            if (icons.TryGetValue(e.id, out var t) && t != null) return t;
            if (!File.Exists(IconPath(e))) return null;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
            t.LoadImage(File.ReadAllBytes(IconPath(e)));
            return icons[e.id] = t;
        }

        public void SetIcon(Emote e, Texture2D picture)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath(e)));
            File.WriteAllBytes(IconPath(e), picture.EncodeToPNG());
            DropIcon(e);
        }

        void DropIcon(Emote e)
        {
            if (icons.TryGetValue(e.id, out var t) && t != null) UnityEngine.Object.DestroyImmediate(t);
            icons.Remove(e.id);
        }

        public void ReleaseIcons()
        {
            foreach (var t in icons.Values) if (t != null) UnityEngine.Object.DestroyImmediate(t);
            icons.Clear();
        }

        // ---- export ----

        string PosePath(Emote e, string ext) => Path.Combine(folder, "poses", e.id + ext);
        string SongPath(Emote e) => Path.Combine(folder, "rdr", e.id, "intro.wav");

        public static string Recipe(Dance d) => string.Format(CultureInfo.InvariantCulture, "{0}|{1:0.00}|face1", d.song?.guid, d.offset); // face1: exported with the face

        string[] PartnerNames(Emote e) => e.places.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(',')[0]).ToArray();
        string PartnerPath(Emote e, string name) => PosePath(e, "-" + name + ".vian");

        string PartnerFace(Emote e, string name) => PosePath(e, "-" + name + ".vface");

        bool FilesThere(Emote e) => PartnerNames(e).All(n => File.Exists(PartnerPath(e, n))) && File.Exists(PosePath(e, ".vian")) && File.Exists(SongPath(e)) && File.Exists(IconPath(e));
        public bool Exported(Emote e) => e.made.Length > 0 && FilesThere(e);
        public static string Recipe(Emote e, List<Dance> dancers) => Recipe(dancers[0]) + (e.group ? "|" + string.Join(",", dancers.Skip(1).Select(d => d.Key)) : "");
        public bool UpToDate(Emote e, List<Dance> dancers) => Exported(e) && (dancers == null || e.made == Recipe(e, dancers));

        // load gives the clip of a dancer; dancers has the player's own first, then the others of a group.
        public void Export(Emote e, List<Dance> dancers, Func<Dance, AnimationClip> load, Action<AnimationClip> done, GameObject dancerPrefab)
        {
            var d = dancers[0];
            if (d.song == null) throw new InvalidOperationException(e.label + " has no song");
            e.made = "";
            Directory.CreateDirectory(Path.Combine(folder, "poses"));
            Directory.CreateDirectory(Path.GetDirectoryName(SongPath(e)));
            var clip = load(d);
            float seconds = MmdVianExport.Export(clip, dancerPrefab, PosePath(e, ".vian"), 0f, e.group, out var own) / 30f;
            MmdFaceExport.Export(clip, PosePath(e, ".vface"), seconds);
            done(clip);
            var places = new List<string>();
            for (int i = 1; e.group && i < dancers.Count; i++)
            {
                clip = load(dancers[i]);
                MmdVianExport.Export(clip, dancerPrefab, PartnerPath(e, "p" + (i + 1)), seconds, true, out var spot);
                MmdFaceExport.Export(clip, PartnerFace(e, "p" + (i + 1)), seconds);
                done(clip);
                places.Add(string.Format(CultureInfo.InvariantCulture, "p{0},{1:0.00},{2:0.00}", i + 1, spot.x - own.x, spot.y - own.y));
            }
            e.places = string.Join(";", places);
            // A fresh dancer: a dance can stretch the legs a little, and the camera is scaled by their length.
            var fresh = UnityEngine.Object.Instantiate(dancerPrefab);
            fresh.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var dancer = fresh.GetComponentsInChildren<Animator>().First(a => a.isHuman);
                bool camera;
                using (var rig = MmdDanceCamera.For(d.number, dancer.humanScale)) camera = rig != null;
                if (camera) MmdCameraExport.Export(d.number, seconds, dancer, PosePath(e, ".vcam"), out _, own);
            }
            finally { UnityEngine.Object.DestroyImmediate(fresh); }
            ExportSong(Path.GetFullPath(d.song.path), SongPath(e), d.offset, seconds, d.song.length);
            e.made = Recipe(e, dancers);
            Save();
        }

        // In game the song and the dance start together, so the song is cut or delayed by the dance's offset.
        static void ExportSong(string source, string target, float offset, float seconds, float songLength)
        {
            string N(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
            var found = Regex.Matches(Run($"-hide_banner -nostats -i \"{source}\" -af ebur128 -f null -"), @"I:\s+(-?[\d.]+) LUFS");
            if (found.Count == 0) throw new InvalidOperationException("could not measure how loud the song is");
            float gain = Loudness - float.Parse(found[found.Count - 1].Groups[1].Value, CultureInfo.InvariantCulture);
            var filter = $"volume={N(gain)}dB,alimiter=limit=0.95:level=disabled";
            if (offset < 0f) filter += $",adelay={Mathf.RoundToInt(-offset * 1000f)}:all=1";
            if (songLength - offset > seconds + 0.5f) filter += $",afade=t=out:st={N(seconds - 0.5f)}:d=0.5";
            Run($"-hide_banner -nostats -y {(offset > 0f ? "-ss " + N(offset) + " " : "")}-i \"{source}\" -vn -af \"{filter}\" -t {N(seconds)} -ar 44100 -ac 2 -c:a pcm_s16le -map_metadata -1 \"{target}\"");
        }

        static string Run(string arguments)
        {
            if (!File.Exists(Ffmpeg)) throw new FileNotFoundException("ffmpeg.exe was not found. Pick it with the ... button beside Send to game.");
            using (var p = Process.Start(new ProcessStartInfo(Ffmpeg, "-nostdin " + arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
            {
                var log = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg: " + log.Trim().Split('\n').Last());
                return log;
            }
        }

        // ---- to the game ----

        const string RemovedMark = "#removed\t";

        static string[] GameList(string game)
        {
            var path = Path.Combine(game, ListName);
            return game.Length > 0 && File.Exists(path) ? File.ReadAllLines(path) : new string[0];
        }

        // Dances taken off in the game's own menu leave this list too. One that was added again since then stays.
        public List<string> TakeOffRemoved(string game)
        {
            var gone = new List<string>();
            bool changed = false;
            foreach (var line in GameList(game))
            {
                bool removed = line.StartsWith(RemovedMark);
                var id = (removed ? line.Substring(RemovedMark.Length) : line).Split('\t')[0];
                var e = emotes.FirstOrDefault(x => x.id == id);
                if (e == null) continue;
                if (!removed) { changed |= !e.sent; e.sent = true; continue; }
                if (!e.sent) continue;
                gone.Add(e.label);
                emotes.Remove(e);
                DropIcon(e);
                changed = true;
            }
            if (changed) Save();
            return gone;
        }

        // Kept in the list, so the game's menu can still bring them back.
        string RemovedLines(string game) => string.Concat(GameList(game)
            .Where(l => l.StartsWith(RemovedMark) && emotes.All(e => e.id != l.Substring(RemovedMark.Length).Split('\t')[0])).Select(l => l + "\r\n"));

        // A dance that waits keeps the length of the file the game has.
        string ListText(string game, List<Emote> waiting) => "# id<tab>name on the wheel<tab>length in seconds\r\n"
            + string.Concat(emotes.Where(Exported).Select(e => string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.0}{3}\r\n", e.id, e.label,
                Seconds(Path.Combine(waiting.Contains(e) ? game : folder, "poses", e.id + ".vian")), e.places.Length > 0 ? "\t" + e.places : ""))) + RemovedLines(game);

        static float Seconds(string vian)
        {
            using (var r = new BinaryReader(File.OpenRead(vian)))
            {
                r.ReadBytes(8);
                float fps = r.ReadSingle();
                return r.ReadUInt32() / fps;
            }
        }

        // The folder is mods\ViceMMD, or mods\Kerosene\addons\local.vicemmd from before 0.5.0.
        static string Plugin(string game)
        {
            var beside = Path.GetFullPath(Path.Combine(game, "..", "ViceMMD.asi"));
            return File.Exists(beside) ? beside : Path.GetFullPath(Path.Combine(game, "..", "..", "..", "ViceMMD.asi"));
        }

        // The game loads a copy of the plugin, so a locked file would not tell.
        public static bool GameRunning => Process.GetProcesses().Any(p => Regex.IsMatch(NameOf(p), "^(larp|vodka|darner|victory)", RegexOptions.IgnoreCase));

        // Empty for a program that closed while the list was read.
        static string NameOf(Process p)
        {
            try { return p.ProcessName; }
            catch (InvalidOperationException) { return ""; }
        }

        // Null when ViceMMD is there, otherwise the reason.
        public static string WhyNotSend(string game)
        {
            if (game.Length == 0) return "Choose the game folder first: press the ... button beside Send to game and pick the ViceMMD folder in your mods folder.";
            var asi = Plugin(game);
            if (!Directory.Exists(game) || !File.Exists(asi)) return "ViceMMD was not found at " + game;
            return null;
        }

        // The files that are new or different in the game folder. While the game runs only new dances may go in; the ones that
        // would replace a file the game may be using wait.
        public List<string> Changed(string game, bool running, out List<Emote> waiting)
        {
            var files = new List<string>();
            waiting = new List<Emote>();
            foreach (var e in emotes.Where(Exported))
            {
                var changed = new[] { PosePath(e, ".vian"), PosePath(e, ".vcam"), PosePath(e, ".vface"), SongPath(e), IconPath(e) }.Concat(PartnerNames(e).SelectMany(n => new[] { PartnerPath(e, n), PartnerFace(e, n) })).Where(File.Exists)
                    .Select(f => f.Substring(folder.Length + 1)).Where(f => !Same(Path.Combine(folder, f), Path.Combine(game, f))).ToList();
                if (running && changed.Any(f => File.Exists(Path.Combine(game, f))) && File.Exists(Path.Combine(game, "poses", e.id + ".vian"))) waiting.Add(e);
                else files.AddRange(changed);
            }
            return files;
        }

        static bool Same(string a, string b)
        {
            var x = new FileInfo(a);
            var y = new FileInfo(b);
            return y.Exists && x.Length == y.Length && Math.Abs((x.LastWriteTimeUtc - y.LastWriteTimeUtc).TotalSeconds) < 2.0;
        }

        public bool ListChanged(string game, List<Emote> waiting)
        {
            var path = Path.Combine(game, ListName);
            return !File.Exists(path) || File.ReadAllText(path) != ListText(game, waiting);
        }

        // Copies what changed and returns where the replaced files were kept, or null when nothing was replaced.
        public string Send(string game, bool running)
        {
            var why = WhyNotSend(game);
            if (why != null) throw new InvalidOperationException(why);
            var backup = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Plugin(game))), "vicemmd-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            for (int n = 2; Directory.Exists(backup); n++) backup = Regex.Replace(backup, @"(-\d{6})(-\d+)?$", "$1-" + n);
            bool kept = false;
            void Keep(string file)
            {
                var old = Path.Combine(game, file);
                if (!File.Exists(old)) return;
                var to = Path.Combine(backup, file);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(old, to);
                kept = true;
            }
            var files = Changed(game, running, out var waiting);
            bool list = ListChanged(game, waiting);
            foreach (var f in files) Keep(f);
            if (list) Keep(ListName);
            foreach (var f in files)
            {
                var to = Path.Combine(game, f);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(Path.Combine(folder, f), to, true);
            }
            // The list goes last and in one piece: a running game reads it as soon as it changes.
            if (list)
            {
                string target = Path.Combine(game, ListName), fresh = target + ".new";
                File.WriteAllText(fresh, ListText(game, waiting), new UTF8Encoding(false));
                for (int tries = 0; ; tries++)
                {
                    try
                    {
                        if (File.Exists(target)) File.Replace(fresh, target, null);
                        else File.Move(fresh, target);
                        break;
                    }
                    catch (IOException) when (tries < 20) { System.Threading.Thread.Sleep(50); }
                }
            }
            foreach (var e in emotes.Where(Exported)) e.sent = true;
            Save();
            return kept ? backup : null;
        }
    }
}
