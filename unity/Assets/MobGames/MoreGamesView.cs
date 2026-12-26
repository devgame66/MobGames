using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MobGames
{
    internal sealed class MoreGamesView
    {
        internal sealed class Card
        {
            internal Catalog.App App;
            internal RawImage Image;
            internal RectTransform Root;
            internal Text ButtonLabel;
            internal bool Featured;
            internal void SetInstalled(bool installed)
            {
                if (installed) ButtonLabel.text = Featured ? "Open game" : "OPEN";
            }
        }

        readonly Canvas canvas;
        readonly RectTransform panel, header, viewport, content, rail, thumb;
        readonly Text toast, state;
        readonly Button retry;
        readonly Action<Catalog.App> activate;
        readonly Font font;
        readonly ScrollRect scroll;
        readonly RectTransform modal;
        internal readonly List<Card> Cards = new List<Card>();
        Rect safe;
        float width, left, cell, pitch;
        double hideAt;
        int columns;
        const float Height = 634, Rows = 490, CardHeight = 231, RowStep = 259;
        static Color C(uint rgb, float alpha = 1) =>
            new Color32((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,(byte)(alpha*255));

        static RectTransform Node(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rect.gameObject.layer = 5;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            return rect;
        }

        static void At(RectTransform r,float x,float y,float w,float h)
        {
            r.anchoredPosition = new Vector2(x,-y);
            r.sizeDelta = new Vector2(w,h);
        }

        static RoundedImage Box(Transform parent,string name,Color fill,float radius,bool hit=false)
        {
            var box = Node(parent,name).gameObject.AddComponent<RoundedImage>();
            box.color = box.Bottom = fill;
            box.Radius = radius;
            box.raycastTarget = hit;
            return box;
        }

        static Button Tap(RoundedImage box, Action action)
        {
            var b = box.gameObject.AddComponent<Button>();
            b.targetGraphic = box;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(()=>action());
            return b;
        }

        Text Label(Transform parent,string text,int size,Color color,bool bold=true,TextAnchor align=TextAnchor.MiddleCenter)
        {
            var t = Node(parent,"Label").gameObject.AddComponent<Text>();
            t.raycastTarget = false;
            t.font = font;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = align;
            t.supportRichText = false;
            t.color = color;
            t.text = text;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Min(size,14);
            t.resizeTextMaxSize = size;
            return t;
        }

        internal MoreGamesView(RectTransform root,Action close,Action retryAction,Action<Catalog.App> open)
        {
            activate = open;
#if UNITY_2022_2_OR_NEWER
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
            canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;
            root.gameObject.AddComponent<GraphicRaycaster>();
            var shade = Box(root,"Backdrop",C(0x030612,.77f),0,true);
            shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.sizeDelta = Vector2.zero;
            Tap(shade,close);
            var surface = Box(root,"Featured Games",C(0x151b30),28,true);
            surface.Bottom = C(0x0e1220);
            panel = surface.rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one*.5f;
            At(Label(panel,"Featured Games",37,Color.white,true,TextAnchor.MiddleLeft).rectTransform,33,16,500,47);
            At(Label(panel,"Free games from our studio",19,C(0xa6b1cf),false,TextAnchor.MiddleLeft).rectTransform,34,61,500,29);
            header = Node(panel,"Actions");
            var exit = Box(header,"Close",C(0x27304c),32,true);
            Tap(exit,close);
            At(exit.rectTransform,118,0,142,64);
            At(Label(exit.transform,"Close",21,Color.white).rectTransform,11,0,80,64);
            for (int i=0;i<2;i++)
            {
                var bar = Box(exit.transform,"Cross",Color.white,1.7f).rectTransform;
                bar.pivot = Vector2.one*.5f;
                At(bar,106,32,24,3.4f);
                bar.localRotation = Quaternion.Euler(0,0,i==0?45:-45);
            }
            var offline = Label(header,"Offline",18,C(0xced4ff));
            At(offline.rectTransform,0,0,108,64);
            offline.name = "Offline";
            offline.gameObject.SetActive(false);

            modal = Node(panel,"Status");
            state = Label(modal,"Loading games…",29,Color.white);
            At(state.rectTransform,0,0,540,90);
            var action = Box(modal,"Retry",C(0x29bb5c),17,true);
            retry = Tap(action,retryAction);
            At(action.rectTransform,170,110,200,60);
            At(Label(action.transform,"Try again",22,Color.white).rectTransform,0,0,200,60);
            retry.gameObject.SetActive(false);

            // A dedicated viewport clips only the scrolling list. The close control never scrolls.
            viewport = Box(panel,"Games",Color.clear,0,true).rectTransform;
            viewport.gameObject.SetActive(false);
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Node(viewport,"Content");
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.scrollSensitivity = 45;
            rail = Box(panel,"Rail",C(0x252d48),2).rectTransform;
            thumb = Box(rail,"Thumb",C(0x7c8ab6),2).rectTransform;
            scroll.onValueChanged.AddListener(_=>UpdateThumb());
            var message = Box(root,"Feedback",C(0x273050),15);
            toast = Label(message.transform,"",18,Color.white);
            message.rectTransform.anchorMin = message.rectTransform.anchorMax = message.rectTransform.pivot = Vector2.one*.5f;
            At(toast.rectTransform,6,0,508,38);
            message.gameObject.SetActive(false);
            Resize();
        }

        void Resize() => Resize(Screen.safeArea, new Vector2(Screen.width,Screen.height));

        internal void Resize(Rect area, Vector2 screen)
        {
            safe = area;
            float h = Mathf.Max(safe.height,1);
            float w = Mathf.Max(safe.width,1);
            float scale = Mathf.Min(h/720f,w/1240f);
            canvas.scaleFactor = scale;
            width = Mathf.Min(1450,w*.86f/scale);
            columns = width >= 1230 ? 4 : 3;
            left = Mathf.Round(width*.294f);
            pitch = (width-left-80)/columns;
            cell = Mathf.Min(pitch-6,217);
            panel.sizeDelta = new Vector2(width,Height);
            panel.anchoredPosition = (safe.center-screen*.5f)/scale;
            At(header,width-286,27,260,64);
            At(modal,(width-540)*.5f,212,540,200);
            At(viewport,left+48,116,pitch*columns,Rows);
            At(rail,width-22,116,4,Rows);
            var tr = (RectTransform)toast.transform.parent;
            tr.sizeDelta = new Vector2(520,38);
            tr.anchoredPosition = panel.anchoredPosition+Vector2.down*337;
            LayoutCards();
        }

        internal void CheckSize()
        {
            if (safe != Screen.safeArea) Resize();
            if (hideAt > 0 && Time.realtimeSinceStartupAsDouble >= hideAt)
            {
                toast.transform.parent.gameObject.SetActive(false);
                hideAt = 0;
            }
        }

        internal void Message(string text)
        {
            toast.text = text;
            hideAt = Time.realtimeSinceStartupAsDouble + 2;
            toast.transform.parent.gameObject.SetActive(true);
        }

        internal void Display(Catalog catalog,bool offline)
        {
            viewport.gameObject.SetActive(catalog != null);
            header.Find("Offline").gameObject.SetActive(offline);
            modal.gameObject.SetActive(catalog == null);
            retry.gameObject.SetActive(catalog == null);
            state.text = "Games unavailable\nCheck your connection and try again.";
            if (catalog == null) return;
            for (int i=0;i<catalog.Apps.Count;i++)
            {
                var app = catalog.Apps[i];
                bool hero = i == 0;
                var bg = Box(hero ? panel : content,app.Id,hero?C(0x2e407f):Color.clear,24,true);
                if (hero) bg.Bottom = C(0x3a2060);
                Tap(bg,()=>activate(app));
                var card = new Card { App=app, Featured=hero, Root=bg.rectTransform };
                Cards.Add(card);
                if (hero)
                {
                    At(Label(bg.transform,"FEATURED",17,C(0xffbf59)).rectTransform,16,16,112,28);
                    if (!string.IsNullOrEmpty(app.Badge))
                    {
                        var tag = Box(bg.transform,"Badge",C(0xffb543),13);
                        At(tag.rectTransform,134,17,62,26);
                        At(Label(tag.transform,app.Badge,15,C(0x211909)).rectTransform,3,0,56,26);
                    }
                }
                var icon = Box(bg.transform,"Icon",C(0x414d82),hero?38:30);
                AtCentered(icon.rectTransform,hero?59:1,hero?168:124,hero?168:124);
                var letters = Label(icon.transform,app.Name.Substring(0,1).ToUpperInvariant(),42,Color.white);
                At(letters.rectTransform,0,0,icon.rectTransform.sizeDelta.x,icon.rectTransform.sizeDelta.y);
                card.Image = Box(icon.transform,"Artwork",Color.white,hero?38:30);
                At(card.Image.rectTransform,0,0,icon.rectTransform.sizeDelta.x,icon.rectTransform.sizeDelta.y);
                card.Image.enabled = false;
                var title = Label(bg.transform,app.Name,hero?29:19,Color.white);
                title.name = "Title";
                if (hero)
                {
                    var sub = Label(bg.transform,app.Tagline,18,C(0xd4d9ef),false);
                    sub.name = "Description";
                }
                var green = Box(bg.transform,"Action",C(0x32c969),hero?15:12);
                green.Bottom = C(0x24b759);
                card.ButtonLabel = Label(green.transform,hero?"Get it free":"GET",hero?24:18,Color.white);
                var ad = Box(green.transform,"Ad",C(0xe53935),0);
                ad.Ribbon = true;
                var label = Label(green.transform,"AD",hero?14:12,Color.white);
                label.resizeTextForBestFit = false;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.name = "AD";
                label.rectTransform.pivot = Vector2.one*.5f;
                label.rectTransform.localRotation = Quaternion.Euler(0,0,-45);
            }
            LayoutCards();
        }

        static void AtCentered(RectTransform r,float y,float w,float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f,1);
            At(r,0,y,w,h);
        }

        void LayoutCards()
        {
            int rows = Mathf.CeilToInt((Cards.Count-1)/(float)columns);
            At(content,0,0,pitch*columns,Mathf.Max(Rows,rows*RowStep-(RowStep-CardHeight)));
            for (int i=0;i<Cards.Count;i++)
            {
                Card c = Cards[i];
                bool hero = c.Featured;
                float w = hero ? left : cell;
                if (hero) At(c.Root,30,116,w,Rows);
                else At(c.Root,(i-1)%columns*pitch+(pitch-cell)*.5f,(i-1)/columns*RowStep,w,CardHeight);
                AtCentered((RectTransform)c.Root.Find("Title"),hero?236:129,w-(hero?36:5),hero?82:53);
                if (hero) AtCentered((RectTransform)c.Root.Find("Description"),322,w-33,77);
                var action = (RectTransform)c.ButtonLabel.transform.parent;
                float bw = hero?w-44:126, bh = hero?62:41, d=hero?45:39;
                AtCentered(action,hero?406:187,bw,bh);
                At(c.ButtonLabel.rectTransform,0,0,bw-(hero?0:9),bh);
                At((RectTransform)action.Find("Ad"),bw-d,0,d,d);
                At((RectTransform)action.Find("AD"),bw-d*.36f,d*.36f,36,24);
            }
            UpdateThumb();
        }

        void UpdateThumb()
        {
            float full = Mathf.Max(Rows,content.sizeDelta.y);
            rail.gameObject.SetActive(full > Rows);
            At(thumb,0,content.anchoredPosition.y*Rows/full,4,Rows*Rows/full);
        }

        internal bool Visible(Card c)
        {
            if (c.Featured) return true;
            float y = -c.Root.anchoredPosition.y-content.anchoredPosition.y;
            return y > -CardHeight*.5f && y < Rows-CardHeight*.5f;
        }
    }
}
