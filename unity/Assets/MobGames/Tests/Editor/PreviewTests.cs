using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MobGames.Tests
{
    public sealed class PreviewTests
    {
        [TestCase(1600,720)]
        [TestCase(1560,720)]
        [TestCase(1280,720)]
        public void RenderPanel(int width,int height)
        {
            var root = new GameObject("Preview", typeof(RectTransform));
            var camera = new GameObject("Camera").AddComponent<Camera>();
            var rt = new RenderTexture(width,height,24);
            var tex = new Texture2D(width,height,TextureFormat.RGB24,false);
            var old = RenderTexture.active;
            var images = new System.Collections.Generic.List<Texture2D>();
            try
            {
                root.layer = 5;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.gray;
                camera.cullingMask = 1 << 5;
                camera.targetTexture = rt;
                bool retried = false;
                var view = new MoreGamesView((RectTransform)root.transform,()=>{},()=>retried=true,a=>{});
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var rect = (RectTransform)root.transform;
                rect.sizeDelta = new Vector2(width,height);
                rect.localScale = Vector3.one;
                rect.position = new Vector3(0,30000,0);
                camera.orthographic = true;
                camera.orthographicSize = height / 2f;
                camera.aspect = (float)width/height;
                camera.transform.position = rect.position + Vector3.back * 20;
                canvas.worldCamera = camera;
                view.Resize(new Rect(0,0,width,height),new Vector2(width,height));
                view.Display(null,true);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                var button = (RectTransform)root.transform.Find("Featured Games/Status/Retry");
                var pointer = new PointerEventData(EventSystem.current) {
                    position = camera.WorldToScreenPoint(button.TransformPoint(button.rect.center))
                };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                root.GetComponent<GraphicRaycaster>().Raycast(pointer,hits);
                Assert.IsNotEmpty(hits, "No graphics at Retry center " + pointer.position);
                Assert.AreSame(button.gameObject,hits[0].gameObject);
                ExecuteEvents.Execute(hits[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
                Assert.IsTrue(retried);
                var catalog = Catalog.Decode(Resources.Load<TextAsset>("MobGames/Offline").text,"com.devgame66.csshot",true);
                view.Display(catalog,false);
                foreach (var c in view.Cards)
                {
                    var icon = new Texture2D(2,2);
                    images.Add(icon);
                    Assert.IsTrue(icon.LoadImage(catalog.Icons[c.App.Id],true));
                    c.Image.texture = icon;
                    c.Image.enabled = true;
                }
                view.Resize(new Rect(0,0,width,height),new Vector2(width,height));
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0,0,width,height),0,0);
                tex.Apply();
                Directory.CreateDirectory("Logs/MobImpl");
                File.WriteAllBytes("Logs/MobImpl/Unity-"+width+".png",tex.EncodeToPNG());
                int green=0, white=0, red=0;
                foreach (var p in tex.GetPixels32())
                {
                    if (p.g>140 && p.r<100 && p.b<140) green++;
                    if (p.r>210 && p.g>210 && p.b>210) white++;
                    if (p.r>180 && p.g<95 && p.b<100) red++;
                }
                Assert.Greater(green,10000,"Missing GET buttons");
                Assert.Greater(white,1000,"Missing text");
                Assert.Greater(red,200,"Missing AD ribbons");
                foreach (var card in view.Cards)
                {
                    if (!view.Visible(card)) continue;
                    var label = card.ButtonLabel.transform.parent.Find("AD");
                    var center = camera.WorldToScreenPoint(label.position);
                    int ink = 0;
                    foreach (var p in tex.GetPixels((int)center.x-10,(int)center.y-10,20,20))
                        if (p.r > .8f && p.g > .8f && p.b > .8f) ink++;
                    Assert.Greater(ink, 8, "Missing rendered AD text on " + card.App.Id);
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = old;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(rt);
                foreach(var icon in images) Object.DestroyImmediate(icon);
            }
        }
    }
}
