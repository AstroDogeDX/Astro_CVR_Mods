using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;

namespace Astro.SwiftKeys;

// A single UI mesh above the keycaps. Points use the same coordinates as hit testing.
internal sealed class SwipeTrail
{
    internal Action Redraw;
    private readonly float scale;
    private readonly Color glow;
    internal SwipeTrail(float scale, Color glow)
    {
        this.scale = scale;
        this.glow = glow;
    }
    private const float Lifetime = .38f;
    private readonly List<(Vector2 point, float time)> points = new(96);

    internal void Sample(Vector2 point, bool start)
    {
        if (start)
        {
            points.Clear();
            Redraw();
        }
        if (point.x < 0 || point.y < 0 || point.x > Panel.Width || point.y > Panel.Height) return;
        point.x *= scale;
        if (points.Count > 0 && (points[^1].point-point).sqrMagnitude < (points.Count == 1 ? 100 : 4)) return;
        if (points.Count == 96) points.RemoveAt(0);
        points.Add((point,Time.unscaledTime));
        Redraw();
    }

    internal void Fade()
    {
        if (points.Count == 0) return;
        int expired = 0;
        while (expired < points.Count && Time.unscaledTime - points[expired].time >= Lifetime) expired++;
        if (expired > 0) points.RemoveRange(0,expired);
        if (expired > 0 || points.Count > 1) Redraw();
    }

    internal void Draw(MeshGenerationContext context)
    {
        if (points.Count < 2) return;
        Draw(null,context.Allocate(points.Count*5,(points.Count-1)*24));
    }

    internal void Draw(VertexHelper mesh, MeshWriteData data)
    {
        if (points.Count < 2) return;
        // Two translucent bands around a bright center, tapering toward the tail.
        for (int i = 0; i < points.Count; i++)
        {
            var (p,time) = points[i];
            var d = points[Math.Min(i+1,points.Count-1)].point - points[Math.Max(i-1,0)].point;
            if (d.sqrMagnitude < .01f) d = p - points[i-1].point;
            var normal = new Vector2(d.y,d.x).normalized;
            var pos = new Vector2(p.x,-p.y);
            float life = Mathf.Clamp01(1-(Time.unscaledTime-time)/Lifetime);
            float strength = life * Mathf.Min(1,(i+1)*.22f);
            float radius = 2+strength*12;
            int first = i*5;
            for (int j = -2; j <= 2; j++)
            {
                float offset = j == 0 ? 0 : Mathf.Sign(j) * radius * (Math.Abs(j) == 1 ? .32f : 1);
                Color tint = j == 0 ? Color.white : glow;
                tint.a = j == 0 ? life : Math.Abs(j) == 1 ? strength*.9f : 0;
                var vertex = pos+normal*offset;
                if (mesh != null) mesh.AddVert(vertex,tint,Vector2.zero);
                else data.SetNextVertex(new Vertex {
                    position = new Vector3(vertex.x,-vertex.y,Vertex.nearZ), tint = tint
                });
                if (i == 0 || j == -2) continue;
                int v = first+j+2;
                if (mesh != null)
                {
                    mesh.AddTriangle(v-6,v-5,v);
                    mesh.AddTriangle(v-6,v,v-1);
                }
                else
                {
                    data.SetNextIndex((ushort)(v-6));
                    data.SetNextIndex((ushort)(v-5));
                    data.SetNextIndex((ushort)v);
                    data.SetNextIndex((ushort)(v-6));
                    data.SetNextIndex((ushort)v);
                    data.SetNextIndex((ushort)(v-1));
                }
            }
        }
    }
}

internal sealed class CanvasTrail : Graphic
{
    internal SwipeTrail Trail;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Trail?.Draw(mesh,null);
    }
}
