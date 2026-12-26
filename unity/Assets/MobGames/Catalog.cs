using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MobGames.Tests")]

namespace MobGames
{
    // Pure managed code. No Unity objects or Android calls on the cache worker.
    internal sealed class Catalog
    {
        internal const int MaxJson = 65536, MaxIcon = 12000;
        internal const string Origin = "https://more.mo-mb.com/";
        internal sealed class App
        {
            internal string Id, Name, Tagline, Badge, IconUrl, Hash;
        }

        internal int Version;
        internal bool Complete = true;
        internal readonly List<App> Apps = new List<App>();
        internal readonly Dictionary<string, byte[]> Icons = new Dictionary<string, byte[]>();
        static readonly Regex Package = new Regex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z");
        static readonly Regex Digest = new Regex(@"^[a-f0-9]{64}\z");

        static string Text(JToken t, int max)
        {
            if (t?.Type != JTokenType.String) return "";
            string s = (string)t;
            return s.Length <= max && s.Trim() == s && !Regex.IsMatch(s, @"[\x00-\x1f]") ? s : "";
        }

        static JObject Object(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { MaxDepth = 8, DateParseHandling = DateParseHandling.None };
            var value = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            return reader.Read() ? null : value;
        }

        internal static Catalog Decode(string json, string self, bool bundled = false)
        {
            if (string.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > (bundled ? 1200000 : MaxJson)) return null;
            try
            {
                var doc = Object(json);
                var root = bundled ? doc?["catalog"] as JObject : doc;
                if (root == null || root["schemaVersion"]?.Type != JTokenType.Integer || (int)root["schemaVersion"] != 1 ||
                    root["version"]?.Type != JTokenType.Integer || (int)root["version"] < 1 ||
                    !(root["apps"] is JArray rows) || rows.Count == 0 || rows.Count > 64) return null;
                var result = new Catalog { Version = (int)root["version"] };
                var ids = new HashSet<string>(StringComparer.Ordinal);
                string featured = Text(root["featuredId"],150);
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!(rows[i] is JObject row)) { result.Complete = false; continue; }
                    string id = Text(row["id"],150), name = Text(row["name"],64);
                    if (id.Length > 0 && !ids.Add(id)) return null;
                    if (i == 0 && (featured.Length == 0 || id != featured)) return null;
                    if (!Package.IsMatch(id) || name.Length == 0 || row["enabled"]?.Type != JTokenType.Boolean ||
                        row["weight"]?.Type != JTokenType.Integer)
                    {
                        result.Complete = false;
                        continue;
                    }
                    if (!(bool)row["enabled"] || (int)row["weight"] < 1 || id == self) continue;
                    var app = new App { Id = id, Name = name, Tagline = Text(row["tagline"],120), Badge = Text(row["badge"],12) };
                    string hash = Text(row["iconSha256"],64);
                    if (Digest.IsMatch(hash))
                    {
                        string expected = Origin + "icon/" + id + ".jpg?v=" + hash.Substring(0,12);
                        if (Text(row["iconUrl"],256) == expected) { app.IconUrl = expected; app.Hash = hash; }
                    }
                    if (app.IconUrl == null) result.Complete = false;
                    result.Apps.Add(app);
                    if (bundled && doc["images"] is JObject images && images[id]?.Type == JTokenType.String)
                    {
                        try
                        {
                            var bytes = Convert.FromBase64String((string)images[id]);
                            if (ValidIcon(bytes, app.Hash)) result.Icons[id] = bytes;
                        }
                        catch (FormatException) { /* One broken icon must not empty the catalog. */ }
                    }
                }
                return result.Apps.Count == 0 ? null : result;
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is FormatException || e is OverflowException || e is InvalidCastException)
            {
                return null;
            }
        }

        internal static bool ValidIcon(byte[] b, string hash)
        {
            if (hash == null || b == null || b.Length < 16 || b.Length > MaxIcon ||
                b[0] != 255 || b[1] != 216 || b[b.Length-2] != 255 || b[b.Length-1] != 217) return false;
            for (int i = 2; i + 9 < b.Length && b[i] == 255;)
            {
                int size = b[i+2]*256 + b[i+3];
                if (size < 2 || i+size+2 > b.Length) return false;
                if (b[i+1] == 194)
                {
                    if (b[i+5]*256+b[i+6] != 128 || b[i+7]*256+b[i+8] != 128) return false;
                    using var sha = SHA256.Create();
                    return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant() == hash;
                }
                i += size + 2;
            }
            return false;
        }

        internal static byte[] Read(string path, int limit)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 0 && info.Length <= limit) return File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return null;
        }

        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false,true);
        internal static Catalog DecodeResponse(byte[] bytes, string self)
        {
            if (bytes == null || bytes.Length > MaxJson) return null;
            try { return Decode(StrictUtf8.GetString(bytes),self); }
            catch (DecoderFallbackException) { return null; }
        }

        internal static Catalog ReadCatalog(string path, string self)
        {
            var c = DecodeResponse(Read(path,MaxJson),self);
            return c != null && c.Complete ? c : null;
        }

        static readonly object WriteLock = new object();
        internal static bool Save(string path, byte[] bytes, string self = null, int version = 0)
        {
            lock (WriteLock)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (version > 0 && (ReadCatalog(path,self)?.Version ?? 0) >= version) return false;
                    var tmp = path + ".tmp";
                    File.WriteAllBytes(tmp,bytes);
                    if (File.Exists(path)) File.Replace(tmp, path, version > 0 ? path + ".bak" : null);
                    else File.Move(tmp,path);
                    return true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
                {
                    return false;
                }
            }
        }
    }
}
