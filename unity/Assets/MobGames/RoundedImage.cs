using UnityEngine;
using UnityEngine.UI;

namespace MobGames
{
    // Solid fills, gradients and JPEG icons share UGUI's material. No extra masks/textures.
    internal sealed class RoundedImage : RawImage
    {
        internal float Radius;
        internal Color Bottom;
        internal bool Ribbon;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width <= 0 || r.height <= 0) return;
            if (Ribbon)
            {
                float a = r.width * .44f, b = r.width;
                vh.AddVert(new Vector3(r.xMax-b,r.yMax),color,Vector2.zero);
                vh.AddVert(new Vector3(r.xMax-a,r.yMax),color,Vector2.zero);
                vh.AddVert(new Vector3(r.xMax,r.yMax-a),color,Vector2.zero);
                vh.AddVert(new Vector3(r.xMax,r.yMax-b),color,Vector2.zero);
                vh.AddTriangle(0,1,2); vh.AddTriangle(2,3,0);
                return;
            }
            float radius = Mathf.Min(Radius,Mathf.Min(r.width,r.height)*.5f);
            const int steps = 7;
            vh.AddVert(r.center,Color.Lerp(Bottom,color,.5f),Vector2.one*.5f);
            for (int q = 0; q < 4; q++)
            {
                float x = q == 0 || q == 3 ? r.xMax-radius : r.xMin+radius;
                float y = q < 2 ? r.yMax-radius : r.yMin+radius;
                for (int j = 0; j <= steps; j++)
                {
                    float angle = (q+j/(float)steps)*Mathf.PI*.5f;
                    var point = new Vector2(x+Mathf.Cos(angle)*radius,y+Mathf.Sin(angle)*radius);
                    var uv = Rect.PointToNormalized(r,point);
                    vh.AddVert(point,Color.Lerp(Bottom,color,uv.y),uv);
                    int n = vh.currentVertCount - 1;
                    if (n > 1) vh.AddTriangle(0,n,n-1);
                }
            }
            vh.AddTriangle(0,1,vh.currentVertCount-1);
        }
    }
}
