using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EcoWash
{
    /// <summary>Accumulates coloured boxes and cylinders into one mesh (one draw call).</summary>
    public class MeshBuilder
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<Color32> _c = new List<Color32>();
        readonly List<int> _t = new List<int>();

        static readonly Vector3[] FaceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        public int VertexCount => _v.Count;

        public void Box(Vector3 center, Vector3 size, Quaternion rot, Color32 col)
        {
            Vector3 h = size * 0.5f;
            foreach (var n in FaceN)
            {
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(n, u);
                Vector3 c = Vector3.Scale(n, h);
                Vector3 du = Vector3.Scale(u, h), dw = Vector3.Scale(w, h);
                int b = _v.Count;
                _v.Add(center + rot * (c - du - dw));
                _v.Add(center + rot * (c + du - dw));
                _v.Add(center + rot * (c + du + dw));
                _v.Add(center + rot * (c - du + dw));
                Vector3 wn = rot * n;
                for (int i = 0; i < 4; i++) { _n.Add(wn); _c.Add(col); }
                _t.Add(b); _t.Add(b + 2); _t.Add(b + 1);
                _t.Add(b); _t.Add(b + 3); _t.Add(b + 2);
            }
        }

        /// <summary>Axis-aligned box from min/max corners.</summary>
        public void BoxMinMax(Vector3 min, Vector3 max, Color32 col) => Box((min + max) * 0.5f, max - min, Quaternion.identity, col);

        public void Cylinder(Vector3 a, Vector3 b, float r, Color32 col, int sides = 6)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Quaternion q = Quaternion.FromToRotation(Vector3.up, d.normalized);
            int start = _v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i * Mathf.PI * 2f / sides;
                Vector3 n = q * new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                _v.Add(a + n * r); _n.Add(n); _c.Add(col);
                _v.Add(b + n * r); _n.Add(n); _c.Add(col);
            }
            for (int i = 0; i < sides; i++)
            {
                int k = start + i * 2;
                _t.Add(k); _t.Add(k + 1); _t.Add(k + 3);
                _t.Add(k); _t.Add(k + 3); _t.Add(k + 2);
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = _v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetColors(_c);
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
