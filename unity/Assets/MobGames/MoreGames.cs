using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MobGames
{
    public sealed class MoreGames : MonoBehaviour
    {
        public static bool IsOpen => current != null;
        public static bool ConsumesBack => IsOpen || closedFrame == Time.frameCount;
        public static event Action<string,string,string> CardEvent;
        static MoreGames current;
        static int closedFrame = -1;
        static string folder, self;
        static string FilePath => Path.Combine(folder, "games.json");
        static Task<Snapshot> initial;
        static Snapshot store;
        static double nextCheck;
        static int failures;
        sealed class Snapshot { internal Catalog Builtin, Best; }
        Action closed;
        string placement;
        MoreGamesView view;
        Catalog shown;
        UnityWebRequest catalogRequest, imageRequest;
        bool finished;
        readonly HashSet<string> impressions = new HashSet<string>();
        readonly Dictionary<string,Texture2D> textures = new Dictionary<string,Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState()
        {
            current = null; initial = null; store = null; closedFrame = -1;
            nextCheck = 0; failures = 0; CardEvent = null;
        }

        // Call from the lobby only. No network or package queries at startup.
        public static void Prepare()
        {
            if (initial != null) return;
            self = Application.identifier;
            folder = Path.Combine(Application.persistentDataPath, "MobGames");
            var resource = Resources.Load<TextAsset>("MobGames/Offline");
            string raw = resource != null ? resource.text : null;
            string path = FilePath, host = self;
            initial = Task.Run(() =>
            {
                var local = Catalog.Decode(raw,host,true);
                var cached = Catalog.ReadCatalog(path,host) ?? Catalog.ReadCatalog(path + ".bak",host);
                var best = (cached?.Version ?? 0) > (local?.Version ?? 0) ? cached : local ?? cached;
                return new Snapshot { Builtin = local, Best = best };
            });
        }

        public static bool Show(string source = "more_games", Action onClose = null)
        {
            if (IsOpen) return false;
            Prepare();
            var go = new GameObject("MobGames",typeof(RectTransform));
            current = go.AddComponent<MoreGames>();
            current.closed = onClose;
            current.placement = source;
            current.Open();
            return true;
        }

        public static void Close()
        {
            if (current != null) current.Dismiss();
        }

        void Open()
        {
            view = new MoreGamesView((RectTransform)transform,Dismiss,Retry,Activate);
            SceneManager.activeSceneChanged += SceneChanged;
            StartCoroutine(Begin());
        }

        IEnumerator Begin()
        {
            yield return null; // Allow the caller to bind analytics and hide native overlays.
            while (!initial.IsCompleted) yield return null;
            if (store == null)
            {
                store = initial.Status == TaskStatus.RanToCompletion ? initial.Result : new Snapshot();
                if (initial.IsFaulted) Debug.LogWarning("MobGames cache load failed: " + initial.Exception.GetBaseException().GetType().Name);
            }
            Bind(store.Best);
            StartCoroutine(Refresh());
        }

        void Bind(Catalog catalog)
        {
            shown = catalog;
            view.Display(catalog,Application.internetReachability == NetworkReachability.NotReachable);
            if (catalog != null) StartCoroutine(LoadVisible());
        }

        void SceneChanged(Scene _, Scene __) => Dismiss();
        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1)) { Dismiss(); return; }
#endif
            view?.CheckSize();
        }

        void Dismiss()
        {
            if (finished) return;
            finished = true;
            closedFrame = Time.frameCount;
            SceneManager.activeSceneChanged -= SceneChanged;
            if (current == this) current = null;
            StopAllCoroutines();
            catalogRequest?.Dispose();
            imageRequest?.Dispose();
            foreach (var tex in textures.Values) Destroy(tex);
            if (gameObject.activeSelf) gameObject.SetActive(false);
            Destroy(gameObject);
            closed?.Invoke();
        }
        void OnDestroy() { if (!finished) Dismiss(); }

        void Retry()
        {
            if (catalogRequest != null || Time.realtimeSinceStartupAsDouble < retryAfter) return;
            nextCheck = 0;
            failures = 0;
            StartCoroutine(Refresh());
        }

        // Hard limit even with chunked responses and no Content-Length.
        sealed class LimitedBody : DownloadHandlerScript
        {
            readonly MemoryStream buffer = new MemoryStream();
            readonly int limit;
            internal LimitedBody(int max) : base(new byte[8192]) { limit = max; }
            protected override bool ReceiveData(byte[] data, int length)
            {
                if (data == null || length < 0 || buffer.Length + length > limit) return false;
                buffer.Write(data,0,length);
                return true;
            }
            internal byte[] Bytes => buffer.ToArray();
        }
        static UnityWebRequest Request(string url, int max) =>
            new UnityWebRequest(url,"GET",new LimitedBody(max),null) { timeout = 5, redirectLimit = 0 };
        double retryAfter;

        IEnumerator Refresh()
        {
            if (Time.realtimeSinceStartupAsDouble < nextCheck || catalogRequest != null) yield break;
            retryAfter = Time.realtimeSinceStartupAsDouble + 5;
            if (shown == null) view.Message("Checking for games…");
            catalogRequest = Request(Catalog.Origin+"games.json",Catalog.MaxJson);
            yield return catalogRequest.SendWebRequest();
            long status = catalogRequest.responseCode;
            byte[] bytes = catalogRequest.result == UnityWebRequest.Result.Success && status == 200 ?
                ((LimitedBody)catalogRequest.downloadHandler).Bytes : null;
            int.TryParse(catalogRequest.GetResponseHeader("Retry-After"),out int delay);
            catalogRequest.Dispose(); catalogRequest = null;
            Catalog incoming = null;
            if (bytes != null)
            {
                var parse = Task.Run(() => Catalog.DecodeResponse(bytes,self));
                while (!parse.IsCompleted) yield return null;
                if (parse.Status == TaskStatus.RanToCompletion) incoming = parse.Result;
            }
            if (incoming != null && incoming.Complete && incoming.Version >= (store.Best?.Version ?? 0))
            {
                failures = 0;
                nextCheck = Time.realtimeSinceStartupAsDouble + 43200;
                if (incoming.Version > (store.Best?.Version ?? 0))
                {
                    store.Best = incoming;
                    string path = FilePath, host = self;
                    _ = Task.Run(() => Catalog.Save(path,bytes,host,incoming.Version));
                }
                if (shown == null) Bind(store.Best);
                yield break;
            }
            if (shown == null && incoming != null) Bind(incoming);
            if (shown == null) view.Message("Could not refresh. Try again later.");
            bool transient = status == 0 || status == 429 || status >= 500;
            failures++;
            int wait = transient && failures <= 2 ? (failures == 1 ? 30 : 300) + UnityEngine.Random.Range(0,8) : 1800;
            nextCheck = Time.realtimeSinceStartupAsDouble + Math.Max(wait,delay);
            retryAfter = Math.Max(retryAfter,Time.realtimeSinceStartupAsDouble + delay);
            if (transient && failures <= 2)
            {
                yield return new WaitForSecondsRealtime((float)(nextCheck - Time.realtimeSinceStartupAsDouble));
                if (catalogRequest == null && Time.realtimeSinceStartupAsDouble >= nextCheck) StartCoroutine(Refresh());
            }
        }

        IEnumerator LoadVisible()
        {
            // Bind the whole visible batch before any slow HTTP request.
            var pending = new List<MoreGamesView.Card>();
            var loaded = new HashSet<string>();
            Predicate<MoreGamesView.Card> visible = view.Visible;
            var local = store.Builtin;
            var idle = new WaitForSecondsRealtime(.15f);
            while (true)
            {
                foreach (var card in view.Cards)
                {
                    if (!view.Visible(card)) continue;
                    var app = card.App;
                    if (impressions.Add(app.Id)) CardEvent?.Invoke("promo_impression",placement,app.Id);
                    if (!loaded.Add(app.Id)) continue;
                    card.SetInstalled(Store.CanOpen(app.Id));
                    byte[] builtin = null;
                    if (local != null) local.Icons.TryGetValue(app.Id,out builtin);
                    if (builtin != null) SetTexture(card,builtin);
                    if (app.IconUrl != null && (builtin == null || local.Apps.Find(x=>x.Id==app.Id)?.Hash != app.Hash)) pending.Add(card);
                    yield return null;
                }
                int index = pending.FindIndex(visible);
                if (index < 0) { yield return idle; continue; }
                var item = pending[index];
                pending.RemoveAt(index);
                var target = item.App;
                string path = Path.Combine(folder,target.Id+".jpg");
                var disk = Task.Run(() => { var b = Catalog.Read(path,Catalog.MaxIcon); return Catalog.ValidIcon(b,target.Hash) ? b : null; });
                while (!disk.IsCompleted) yield return null;
                if (disk.Status == TaskStatus.RanToCompletion && disk.Result != null) { SetTexture(item,disk.Result); continue; }
                imageRequest = Request(target.IconUrl,Catalog.MaxIcon);
                yield return imageRequest.SendWebRequest();
                byte[] bytes = imageRequest.result == UnityWebRequest.Result.Success && imageRequest.responseCode==200 ?
                    ((LimitedBody)imageRequest.downloadHandler).Bytes : null;
                imageRequest.Dispose(); imageRequest = null;
                if (Catalog.ValidIcon(bytes,target.Hash) && SetTexture(item,bytes)) _ = Task.Run(() => Catalog.Save(path,bytes));
            }
        }

        bool SetTexture(MoreGamesView.Card card,byte[] bytes)
        {
            var tex = new Texture2D(2,2,TextureFormat.RGB24,false);
            if (!tex.LoadImage(bytes,true)) { Destroy(tex); return false; }
            tex.wrapMode = TextureWrapMode.Clamp;
            if (textures.TryGetValue(card.App.Id,out var old)) Destroy(old);
            textures[card.App.Id] = tex;
            card.Image.texture = tex;
            card.Image.enabled = true;
            return true;
        }

        void Activate(Catalog.App app)
        {
            CardEvent?.Invoke("promo_click",placement,app.Id);
            if (Store.TryLaunch(app.Id,placement)) return;
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                view.Message("You’re offline. Connect to visit the store.");
                return;
            }
            Application.OpenURL("https://play.google.com/store/apps/details?id="+app.Id+"&referrer="+Store.Referrer(placement));
        }
    }
}
