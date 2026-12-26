using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MobGames.Tests
{
    public sealed class CatalogTests
    {
        const string Host = "com.devgame66.csshot";
        string Raw => Resources.Load<TextAsset>("MobGames/Offline").text;
        JObject Source => (JObject)JObject.Parse(Raw)["catalog"];

        [Test]
        public void OfflineArtworkMatchesAndSelfIsExcluded()
        {
            var all = Catalog.Decode(Raw,"",true);
            Assert.IsTrue(all.Complete);
            Assert.AreEqual(all.Apps.Count,all.Icons.Count);
            Assert.AreEqual((string)Source["featuredId"],all.Apps[0].Id);
            var filtered = Catalog.Decode(Raw,Host,true);
            Assert.IsFalse(filtered.Apps.Any(a=>a.Id==Host));
            Assert.IsFalse(Catalog.ValidIcon(new byte[16],all.Apps[0].Hash));
            Assert.AreEqual(all.Apps[1].Id,Catalog.Decode(Raw,all.Apps[0].Id,true).Apps[0].Id);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{}")]
        [TestCase("<html>404</html>")]
        [TestCase("{\"apps\":[")]
        [TestCase("{\"schemaVersion\":1,\"version\":2,\"apps\":[]}")]
        public void BadResponsesAreRejected(string raw) => Assert.IsNull(Catalog.Decode(raw,Host));

        [Test]
        public void InvalidUtf8InsideValidNameCannotReplaceCache()
        {
            var doc = Source;
            doc["apps"][0]["name"] = "~";
            var bytes = Encoding.UTF8.GetBytes(doc.ToString());
            bytes[Array.IndexOf(bytes,(byte)'~')] = 0xff;
            Assert.IsNull(Catalog.DecodeResponse(bytes,Host));
        }

        [Test]
        public void RejectsDuplicatesUnsupportedFormatAndOversize()
        {
            var doc = Source;
            doc["apps"][1]["id"] = (string)doc["featuredId"];
            Assert.IsNull(Catalog.Decode(doc.ToString(),Host));
            doc = Source;
            doc["schemaVersion"] = 2;
            Assert.IsNull(Catalog.Decode(doc.ToString(),Host));
            Assert.IsNull(Catalog.Decode(new string(' ',65537)+Source,Host));
        }

        [Test]
        public void PartialRowsCannotOverrideSnapshotOrLoadForeignImages()
        {
            var doc = Source;
            doc["apps"][0]["name"] = "";
            doc["apps"][1]["iconUrl"] = "https://example.org/icon.jpg";
            var partial = Catalog.Decode(doc.ToString(),Host);
            Assert.IsFalse(partial.Complete);
            Assert.AreEqual((string)doc["apps"][1]["id"],partial.Apps[0].Id);
            Assert.IsNull(partial.Apps[0].IconUrl);
        }

        [Test]
        public void SavingNewerCatalogKeepsBackupAndRejectsLateWriter()
        {
            string dir = Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir,"catalog.json");
            try
            {
                var doc = Source;
                doc["version"] = 2;
                var a = Encoding.UTF8.GetBytes(doc.ToString());
                doc["version"] = 3;
                var b = Encoding.UTF8.GetBytes(doc.ToString());
                Assert.IsTrue(Catalog.Save(path,a,Host,2));
                Assert.IsTrue(Catalog.Save(path,b,Host,3));
                Assert.IsFalse(Catalog.Save(path,a,Host,2));
                Assert.AreEqual(3,Catalog.ReadCatalog(path,Host).Version);
                Assert.AreEqual(2,Catalog.ReadCatalog(path+".bak",Host).Version);
            }
            finally
            {
                foreach (var name in new[]{path,path+".bak",path+".tmp"}) File.Delete(name);
                if (Directory.Exists(dir)) Directory.Delete(dir);
            }
        }

        [Test]
        public void EnglishPanelHasCloseRetryAndOneAdLabelPerGame()
        {
            var root = new GameObject("MoreGamesTest",typeof(RectTransform));
            try
            {
                bool closed = false, retry = false;
                var ui = new MoreGamesView((RectTransform)root.transform,()=>closed=true,()=>retry=true,_=>{});
                ui.Display(null,true);
                root.GetComponentsInChildren<Button>().Single(b=>b.name=="Retry").onClick.Invoke();
                Assert.IsTrue(retry);
                var catalog = Catalog.Decode(Raw,Host,true);
                ui.Display(catalog,false);
                Canvas.ForceUpdateCanvases();
                Assert.AreEqual(catalog.Apps.Count,ui.Cards.Count);
                Assert.AreEqual(ui.Cards.Count,root.GetComponentsInChildren<Text>().Count(t=>t.text=="AD"));
                ui.Cards[0].SetInstalled(true);
                Assert.AreEqual("Open game",ui.Cards[0].ButtonLabel.text);
                root.GetComponentsInChildren<Button>().Single(b=>b.name=="Close").onClick.Invoke();
                Assert.IsTrue(closed);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
