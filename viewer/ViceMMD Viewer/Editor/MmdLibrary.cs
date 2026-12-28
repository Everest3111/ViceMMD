using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace MmdViewer
{
    public enum MatchState { Good, Check, Guess, None, Confirmed }

    public class Song
    {
        public string path, guid, name;
        public float length;
    }

    [Serializable]
    public class SongInfo
    {
        public int number;
        public string title, artist, motion, camera;
    }

    [Serializable]
    class SongTitles
    {
        public List<SongInfo> songs = new List<SongInfo>();
    }

    public class Dance
    {
        public int number = -1;
        public SongInfo info;
        public string path, guid, name;
        public float length;
        public Song song;
        public MatchState state = MatchState.None;
        public float offset;
        public string Key => guid + "/" + name;
        public float LengthDiff => song == null ? 0f : length - song.length;
    }

    [Serializable]
    public class SavedPair
    {
        public string dance, songGuid;
        public float offset;
        public bool confirmed;
    }

    [Serializable]
    public class SavedPairs
    {
        public List<SavedPair> pairs = new List<SavedPair>();
    }

    public class MmdLibrary
    {
        public const float MinLength = 20f;
        public const float GoodDiff = 10f;
        public const float GuessDiff = 5f;
        const string SavePath = "ProjectSettings/MmdViewerPairs.json";

        public readonly List<Dance> dances = new List<Dance>();
        public readonly List<Song> songs = new List<Song>();
        Dictionary<int, SongInfo> titles = new Dictionary<int, SongInfo>();
        SavedPairs saved = new SavedPairs();

        public string TitleOf(Song song) => titles.TryGetValue(LeadingNumber(song.name), out var info) ? info.title : "";

        public void Scan(string folder)
        {
            dances.Clear();
            songs.Clear();
            var where = new[] { folder };
            try
            {
                var clipPaths = AssetDatabase.FindAssets("t:AnimationClip", where).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToArray();
                for (int i = 0; i < clipPaths.Length; i++)
                {
                    if (i % 20 == 0 && EditorUtility.DisplayCancelableProgressBar("ViceMMD", "Dances: " + Path.GetFileName(clipPaths[i]), (float)i / clipPaths.Length))
                        break;
                    AddDances(clipPaths[i]);
                }
                var songPaths = AssetDatabase.FindAssets("t:AudioClip", where).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToArray();
                for (int i = 0; i < songPaths.Length; i++)
                {
                    if (i % 10 == 0 && EditorUtility.DisplayCancelableProgressBar("ViceMMD", "Songs: " + Path.GetFileName(songPaths[i]), (float)i / songPaths.Length))
                        break;
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(songPaths[i]);
                    if (clip == null || clip.length < MinLength) continue;
                    songs.Add(new Song { path = songPaths[i], guid = AssetDatabase.AssetPathToGUID(songPaths[i]), name = clip.name, length = clip.length });
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            dances.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            songs.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            LoadTitles();
            foreach (var d in dances) Identify(d, titles);
            Match(dances, songs);
            LoadSaved();
        }

        // Everyone who dances to this song together, this dancer first. Alone: only this one.
        public List<Dance> GroupOf(Dance d) => d.number < 0 ? new List<Dance> { d }
            : new[] { d }.Concat(dances.Where(o => o != d && o.number == d.number)).ToList();

        void LoadTitles()
        {
            titles = new Dictionary<int, SongInfo>();
            var guid = AssetDatabase.FindAssets("SongTitles t:TextAsset").FirstOrDefault();
            if (guid == null) return;
            var file = JsonUtility.FromJson<SongTitles>(AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(guid)).text);
            foreach (var info in file.songs) titles[info.number] = info;
        }

        // Most dances start with their song number; the few that do not are found by the first word of the title.
        public static void Identify(Dance d, Dictionary<int, SongInfo> titles)
        {
            d.number = LeadingNumber(d.name);
            if (d.number < 0)
            {
                var word = FirstWord(d.name);
                var hits = word.Length < 4 ? new List<SongInfo>() : titles.Values.Where(i => FirstWord(i.title) == word).ToList();
                if (hits.Count == 1) d.number = hits[0].number;
            }
            titles.TryGetValue(d.number, out d.info);
        }

        static string FirstWord(string text) => Regex.Match(text.ToLowerInvariant(), "[a-z]+").Value;

        void AddDances(string path)
        {
            var guid = AssetDatabase.AssetPathToGUID(path);
            if (path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase) && ReadClipTail(path, out bool humanoid, out float start, out float stop))
            {
                if (humanoid && stop - start >= MinLength)
                    dances.Add(new Dance { path = path, guid = guid, name = Path.GetFileNameWithoutExtension(path), length = stop - start });
                return;
            }
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                if (clip.isHumanMotion && clip.length >= MinLength && !clip.name.StartsWith("__preview__"))
                    dances.Add(new Dance { path = path, guid = guid, name = clip.name, length = clip.length });
        }

        // Dance clips are up to 80 MB of text; the type and length are at the very end, so loading the clip is not needed.
        public static bool ReadClipTail(string path, out bool humanoid, out float start, out float stop)
        {
            humanoid = false;
            start = stop = 0f;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int n = (int)Math.Min(256 * 1024, f.Length);
                var buf = new byte[n];
                f.Seek(-n, SeekOrigin.End);
                int got = 0;
                while (got < n)
                {
                    int r = f.Read(buf, got, n - got);
                    if (r <= 0) break;
                    got += r;
                }
                var text = Encoding.ASCII.GetString(buf, 0, got);
                int bind = text.LastIndexOf("m_ClipBindingConstant:", StringComparison.Ordinal);
                int set = text.LastIndexOf("m_AnimationClipSettings:", StringComparison.Ordinal);
                if (bind < 0 || set < bind) return false;
                humanoid = text.IndexOf("customType: 8", bind, set - bind, StringComparison.Ordinal) >= 0;
                return Number(text, "m_StartTime: ", set, out start) && Number(text, "m_StopTime: ", set, out stop);
            }
        }

        static bool Number(string text, string field, int from, out float value)
        {
            value = 0f;
            int i = text.IndexOf(field, from, StringComparison.Ordinal);
            if (i < 0) return false;
            i += field.Length;
            int e = text.IndexOf('\n', i);
            return float.TryParse(text.Substring(i, e - i).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        public static int LeadingNumber(string name)
        {
            var m = Regex.Match(name, @"^\s*0*(\d{1,6})");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        public static string CleanName(string name)
        {
            var s = name.ToLowerInvariant();
            s = Regex.Replace(s, @"_?vmd$|motion|dance|audio|music|song|bgm", " ");
            s = Regex.Replace(s, @"\bv?\d+\b", " ");
            return Regex.Replace(s, @"[\s_\-().\[\]]+", "");
        }

        public static void Match(List<Dance> dances, List<Song> songs)
        {
            var used = new HashSet<Song>();
            foreach (var d in dances)
            {
                d.song = null;
                d.state = MatchState.None;
                int num = d.number >= 0 ? d.number : LeadingNumber(d.name);
                var clean = CleanName(d.name);
                var same = num >= 0
                    ? songs.Where(s => LeadingNumber(s.name) == num)
                    : songs.Where(s => LeadingNumber(s.name) < 0 && SameName(clean, CleanName(s.name)));
                var best = Nearest(same, d.length);
                if (best == null) continue;
                d.song = best;
                used.Add(best);
                d.state = Mathf.Abs(d.LengthDiff) <= GoodDiff ? MatchState.Good : MatchState.Check;
            }
            var free = songs.Where(s => !used.Contains(s)).ToList();
            foreach (var d in dances.Where(d => d.song == null))
            {
                var best = Nearest(free, d.length);
                if (best == null || Mathf.Abs(d.length - best.length) > GuessDiff) continue;
                d.song = best;
                d.state = MatchState.Guess;
            }
        }

        static bool SameName(string a, string b)
        {
            if (a.Length == 0 || b.Length == 0) return false;
            return a == b || Mathf.Min(a.Length, b.Length) >= 4 && (a.Contains(b) || b.Contains(a));
        }

        static Song Nearest(IEnumerable<Song> songs, float length)
        {
            return songs.OrderBy(s => Mathf.Abs(s.length - length)).FirstOrDefault();
        }

        void LoadSaved()
        {
            saved = File.Exists(SavePath) ? JsonUtility.FromJson<SavedPairs>(File.ReadAllText(SavePath)) ?? new SavedPairs() : new SavedPairs();
            var byKey = new Dictionary<string, SavedPair>();
            foreach (var p in saved.pairs) byKey[p.dance] = p;
            foreach (var d in dances)
            {
                if (!byKey.TryGetValue(d.Key, out var p)) continue;
                var song = songs.FirstOrDefault(s => s.guid == p.songGuid);
                if (song != null) d.song = song;
                d.offset = p.offset;
                if (p.confirmed && d.song != null) d.state = MatchState.Confirmed;
            }
        }

        public void Save(Dance d)
        {
            saved.pairs.RemoveAll(p => p.dance == d.Key);
            saved.pairs.Add(new SavedPair { dance = d.Key, songGuid = d.song?.guid ?? "", offset = d.offset, confirmed = d.state == MatchState.Confirmed });
            File.WriteAllText(SavePath, JsonUtility.ToJson(saved, true));
        }
    }
}
