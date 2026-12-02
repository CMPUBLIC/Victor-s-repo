using Unity.Collections;
using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// The paintable grime layer on one machine.
    ///
    /// On Init the mesh is rasterised in UV space on the CPU so every texel of the grime
    /// mask knows its object-space position, normal and surface area. Cleaning is then a
    /// world-space brush: every texel within the brush radius loses grime, regardless of UV
    /// seams. Because the data lives on the CPU, the clean percentage is exact and needs no
    /// GPU read-back.
    /// </summary>
    [DisallowMultipleComponent]
    public class GrimeSurface : MonoBehaviour
    {
        const float SnapToClean = 0.04f;

        public GrimeType Grime { get; private set; }
        public MeshRenderer Renderer { get; private set; }
        public Bounds LocalBounds { get; private set; }

        /// <summary>Total grime at the start (thickness x square metres).</summary>
        public float InitialVolume => _initialTotal;
        public float RemainingVolume => Mathf.Max(0f, _remaining);
        public float CleanFraction => _initialTotal <= 0f ? 1f : Mathf.Clamp01(1f - _remaining / _initialTotal);

        int _res;
        Vector3[] _pos;      // object-space position per texel
        Vector3[] _nrm;      // object-space normal per texel
        float[] _amount;     // grime left per texel
        float[] _area;       // m^2 represented by the texel (0 for seam padding texels)
        bool[] _valid;       // texel maps to the surface (covered or seam padding)
        byte[] _maskBytes;
        Texture2D _mask;
        Material _material;
        bool _texDirty;
        float _initialTotal, _remaining;

        // uniform grid over texel positions for fast brush queries
        Vector3 _gridMin;
        float _cellSize;
        Vector3Int _dims;
        int[] _cellStart, _cellItems;

        static readonly int GrimeMaskId = Shader.PropertyToID("_GrimeMask");
        static readonly int GrimeTexId = Shader.PropertyToID("_GrimeTex");
        static readonly int GrimeScaleId = Shader.PropertyToID("_GrimeScale");
        static readonly int GrimeSmoothId = Shader.PropertyToID("_GrimeSmoothness");
        static readonly int EdgeId = Shader.PropertyToID("_EdgeSharpness");
        static readonly int BrushPosId = Shader.PropertyToID("_BrushPos");
        static readonly int BrushRadiusId = Shader.PropertyToID("_BrushRadius");
        static readonly int BrushColorId = Shader.PropertyToID("_BrushColor");
        static readonly int BrushOnId = Shader.PropertyToID("_BrushOn");
        static readonly int WetnessId = Shader.PropertyToID("_Wetness");
        static readonly int ScanId = Shader.PropertyToID("_Scan");

        // ------------------------------------------------------------------ setup
        public void Init(GrimeType grime, int resolution, float thickness, float brushCellSize, int seed)
        {
            Grime = grime;
            _res = Mathf.Clamp(Mathf.NextPowerOfTwo(resolution), 64, 1024);

            var mf = GetComponent<MeshFilter>();
            Renderer = GetComponent<MeshRenderer>();
            var mesh = mf.sharedMesh;
            LocalBounds = mesh.bounds;

            if (GetComponent<MeshCollider>() == null)
                gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;

            Rasterise(mesh);
            DilateSeams(2);
            HiddenTexels = CullUnreachable(mesh);
            SeedGrime(thickness, seed);
            BuildGrid(Mathf.Max(0.05f, brushCellSize));
            CreateMaterial(mesh);
        }

        /// <summary>How many surface texels were found to be buried inside other parts.</summary>
        public int HiddenTexels { get; private set; }

        /// <summary>
        /// The machines are built from overlapping parts, so some surfaces sit inside other
        /// parts where no spray can reach. Cast a few rays outward from every texel (batched
        /// on worker threads); if none escape, the texel is excluded from the progress total.
        /// </summary>
        int CullUnreachable(Mesh mesh)
        {
            var ids = new System.Collections.Generic.List<int>();
            for (int i = 0; i < _area.Length; i++) if (_area[i] > 0f) ids.Add(i);
            if (ids.Count == 0) return 0;

            Physics.SyncTransforms();
            float extent = mesh.bounds.extents.magnitude * transform.lossyScale.x;
            float eps = extent * 0.002f;
            float dist = extent * 2.5f;
            const int R = 5;
            var qp = new QueryParameters(Physics.DefaultRaycastLayers, false, QueryTriggerInteraction.Ignore, true);
            var cmds = new NativeArray<RaycastCommand>(ids.Count * R, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(ids.Count * R, Allocator.TempJob);
            for (int k = 0; k < ids.Count; k++)
            {
                int i = ids[k];
                Vector3 n = transform.TransformDirection(_nrm[i]).normalized;
                if (n.sqrMagnitude < 0.5f) n = Vector3.up;
                Vector3 p = transform.TransformPoint(_pos[i]) + n * eps;
                Vector3 t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 b = Vector3.Cross(n, t);
                cmds[k * R + 0] = new RaycastCommand(p, n, qp, dist);
                cmds[k * R + 1] = new RaycastCommand(p, (n + t * 1.2f).normalized, qp, dist);
                cmds[k * R + 2] = new RaycastCommand(p, (n - t * 1.2f).normalized, qp, dist);
                cmds[k * R + 3] = new RaycastCommand(p, (n + b * 1.2f).normalized, qp, dist);
                cmds[k * R + 4] = new RaycastCommand(p, (n - b * 1.2f).normalized, qp, dist);
            }
            RaycastCommand.ScheduleBatch(cmds, hits, 256, 1).Complete();
            var own = GetComponent<MeshCollider>();
            int hidden = 0;
            for (int k = 0; k < ids.Count; k++)
            {
                bool escapes = false;
                for (int r = 0; r < R && !escapes; r++)
                    if (hits[k * R + r].collider != own) escapes = true;   // nothing, or the hangar/floor first
                if (!escapes)
                {
                    _area[ids[k]] = 0f;   // still drawn, but no longer counts toward progress
                    hidden++;
                }
            }
            cmds.Dispose();
            hits.Dispose();
            return hidden;
        }

        void Rasterise(Mesh mesh)
        {
            int n = _res * _res;
            _pos = new Vector3[n];
            _nrm = new Vector3[n];
            _amount = new float[n];
            _area = new float[n];
            _valid = new bool[n];

            var verts = mesh.vertices;
            var norms = mesh.normals;
            var uvs = mesh.uv;
            var tris = mesh.triangles;
            if (uvs == null || uvs.Length != verts.Length)
            {
                Debug.LogError($"[EcoWash] {name} has no UV0 - grime cannot be painted.");
                return;
            }

            var hits = new System.Collections.Generic.List<int>(256);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector2 a = uvs[i0] * _res, b = uvs[i1] * _res, c = uvs[i2] * _res;
                float denom = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                if (Mathf.Abs(denom) < 1e-9f) continue;

                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), 0, _res - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), 0, _res - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))), 0, _res - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))), 0, _res - 1);

                Vector3 pa = verts[i0], pb = verts[i1], pc = verts[i2];
                Vector3 na = norms[i0], nb = norms[i1], nc = norms[i2];
                float triArea = Vector3.Cross(pb - pa, pc - pa).magnitude * 0.5f;

                hits.Clear();
                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / denom;
                    float w1 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / denom;
                    float w2 = 1f - w0 - w1;
                    const float eps = -0.0001f;
                    if (w0 < eps || w1 < eps || w2 < eps) continue;
                    int idx = y * _res + x;
                    _pos[idx] = pa * w0 + pb * w1 + pc * w2;
                    _nrm[idx] = (na * w0 + nb * w1 + nc * w2).normalized;
                    _valid[idx] = true;
                    hits.Add(idx);
                }
                if (hits.Count == 0) continue;
                float per = triArea / hits.Count;
                foreach (int idx in hits) _area[idx] = per;
            }
        }

        /// <summary>Pads UV islands outward so bilinear filtering never shows a bare seam.</summary>
        void DilateSeams(int passes)
        {
            var filled = new System.Collections.Generic.List<(int idx, int src)>();
            for (int p = 0; p < passes; p++)
            {
                filled.Clear();
                for (int y = 0; y < _res; y++)
                for (int x = 0; x < _res; x++)
                {
                    int idx = y * _res + x;
                    if (_valid[idx]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0);
                        int ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= _res || ny >= _res) continue;
                        int nidx = ny * _res + nx;
                        if (_valid[nidx]) { filled.Add((idx, nidx)); break; }
                    }
                }
                foreach (var (idx, src) in filled)
                {
                    _pos[idx] = _pos[src];
                    _nrm[idx] = _nrm[src];
                    _valid[idx] = true; // _area stays 0: padding never counts toward progress
                }
            }
        }

        void SeedGrime(float thickness, int seed)
        {
            var b = LocalBounds;
            Vector3 size = Vector3.Max(b.size, Vector3.one * 0.01f);
            float scale = 2.2f / Mathf.Max(size.x, Mathf.Max(size.y, size.z)); // noise frequency relative to machine
            _initialTotal = 0f;
            for (int i = 0; i < _amount.Length; i++)
            {
                if (!_valid[i]) continue;
                Vector3 p = _pos[i];
                float h = (p.y - b.min.y) / size.y; // 0 = feet, 1 = top
                float n1 = Noise3(p * scale * 2f, seed);
                float n2 = Noise3(p * scale * 7f, seed + 17);
                float n = n1 * 0.7f + n2 * 0.3f;
                float up = Mathf.Clamp01(_nrm[i].y);
                float a;
                switch (Grime)
                {
                    case GrimeType.Mud:   // splashed up from the ground, heaviest on legs and feet
                        a = 1.35f - h * 1.15f + (n - 0.5f) * 0.9f + up * 0.2f;
                        break;
                    case GrimeType.Vines: // grows up from the ground, tendrils reach the top
                        a = (0.95f - h) * 2.2f + (n - 0.5f) * 1.6f;
                        if (n2 > 0.62f) a = Mathf.Max(a, (n2 - 0.62f) * 4f);
                        break;
                    case GrimeType.Rust:  // patchy corrosion, worse where water pools on top faces
                        a = Mathf.SmoothStep(0f, 1f, (n - 0.2f) * 3.0f) * 1.25f + up * 0.4f + (1f - h) * 0.15f;
                        break;
                    default:              // dust settles on upward surfaces, a film everywhere else
                        a = 0.55f + (n - 0.5f) * 0.6f + up * 0.6f;
                        break;
                }
                a *= thickness;
                if (a < 0.12f) a = 0f;
                a = Mathf.Min(a, 1.8f);
                _amount[i] = a;
                _initialTotal += a * _area[i];
            }
            _remaining = _initialTotal;
        }

        void BuildGrid(float cellSize)
        {
            var b = LocalBounds;
            _cellSize = cellSize;
            _gridMin = b.min - Vector3.one * 0.01f;
            Vector3 span = b.size + Vector3.one * 0.02f;
            _dims = new Vector3Int(
                Mathf.Max(1, Mathf.CeilToInt(span.x / cellSize)),
                Mathf.Max(1, Mathf.CeilToInt(span.y / cellSize)),
                Mathf.Max(1, Mathf.CeilToInt(span.z / cellSize)));
            int cells = _dims.x * _dims.y * _dims.z;
            var cellOf = new int[_amount.Length];
            var counts = new int[cells + 1];
            for (int i = 0; i < _amount.Length; i++)
            {
                if (!_valid[i]) { cellOf[i] = -1; continue; }
                int c = CellIndex(_pos[i]);
                cellOf[i] = c;
                counts[c + 1]++;
            }
            for (int c = 0; c < cells; c++) counts[c + 1] += counts[c];
            _cellStart = (int[])counts.Clone();
            _cellItems = new int[counts[cells]];
            var cursor = (int[])counts.Clone();
            for (int i = 0; i < cellOf.Length; i++)
                if (cellOf[i] >= 0) _cellItems[cursor[cellOf[i]]++] = i;
        }

        int CellIndex(Vector3 p)
        {
            int x = Mathf.Clamp((int)((p.x - _gridMin.x) / _cellSize), 0, _dims.x - 1);
            int y = Mathf.Clamp((int)((p.y - _gridMin.y) / _cellSize), 0, _dims.y - 1);
            int z = Mathf.Clamp((int)((p.z - _gridMin.z) / _cellSize), 0, _dims.z - 1);
            return (z * _dims.y + y) * _dims.x + x;
        }

        void CreateMaterial(Mesh mesh)
        {
            _maskBytes = new byte[_res * _res];
            for (int i = 0; i < _maskBytes.Length; i++)
                _maskBytes[i] = (byte)(Mathf.Clamp01(_amount[i]) * 255f);
            _mask = new Texture2D(_res, _res, TextureFormat.R8, false, true)
            {
                name = name + "_GrimeMask",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            _mask.LoadRawTextureData(_maskBytes);
            _mask.Apply(false);

            var template = Resources.Load<Material>("EcoWash/MachineGrime");
            _material = template != null ? new Material(template) : new Material(Shader.Find("EcoWash/MachineGrime"));
            _material.name = name + "_Paint";
            _material.SetTexture(GrimeMaskId, _mask);
            _material.SetTexture(GrimeTexId, GrimeTextureFactory.Get(Grime));
            float extent = Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z));
            _material.SetFloat(GrimeScaleId, Mathf.Clamp(3.5f / extent, 0.12f, 3f));
            GrimeInfo.SurfaceParams(Grime, out float smooth, out float edge);
            _material.SetFloat(GrimeSmoothId, smooth);
            _material.SetFloat(EdgeId, edge);
            var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < mats.Length; i++) mats[i] = _material;
            Renderer.sharedMaterials = mats;
        }

        /// <summary>Distance from a world point to the nearest surface texel (capped at maxDist).</summary>
        public float DistanceToSurface(Vector3 worldPoint, float maxDist)
        {
            if (_pos == null) return float.MaxValue;
            Vector3 p = transform.InverseTransformPoint(worldPoint);
            float r = maxDist / Mathf.Max(1e-4f, transform.lossyScale.x);
            float best = r * r;
            bool found = false;
            int reach = Mathf.CeilToInt(r / _cellSize);
            Vector3 g = (p - _gridMin) / _cellSize;
            int cx = Mathf.FloorToInt(g.x), cy = Mathf.FloorToInt(g.y), cz = Mathf.FloorToInt(g.z);
            for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(_dims.z - 1, cz + reach); z++)
            for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(_dims.y - 1, cy + reach); y++)
            for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(_dims.x - 1, cx + reach); x++)
            {
                int c = (z * _dims.y + y) * _dims.x + x;
                for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                {
                    float d2 = (_pos[_cellItems[k]] - p).sqrMagnitude;
                    if (d2 < best) { best = d2; found = true; }
                }
            }
            return found ? Mathf.Sqrt(best) * transform.lossyScale.x : float.MaxValue;
        }

        /// <summary>How many texels were dropped because no standing spot is within tool reach.</summary>
        public int OutOfReachTexels { get; private set; }

        /// <summary>
        /// Drops texels that the technician cannot reach from any standing position (floor or
        /// scaffold deck) with clear line of sight, so the clean target is always achievable.
        /// </summary>
        public void CullOutOfReach(System.Collections.Generic.List<Vector3> eyes, float reach)
        {
            OutOfReachTexels = 0;
            if (eyes == null || eyes.Count == 0) return;
            // hash eyes into a grid with cell = reach
            var grid = new System.Collections.Generic.Dictionary<Vector3Int, System.Collections.Generic.List<int>>();
            Vector3Int Key(Vector3 v) => new Vector3Int(Mathf.FloorToInt(v.x / reach), Mathf.FloorToInt(v.y / reach), Mathf.FloorToInt(v.z / reach));
            for (int e = 0; e < eyes.Count; e++)
            {
                var key = Key(eyes[e]);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new System.Collections.Generic.List<int>();
                list.Add(e);
            }

            const int MaxEyes = 3;
            var texels = new System.Collections.Generic.List<int>();
            var cmdList = new System.Collections.Generic.List<RaycastCommand>();
            var owners = new System.Collections.Generic.List<int>();
            var qp = new QueryParameters(Physics.DefaultRaycastLayers, false, QueryTriggerInteraction.Ignore, false);
            float r2 = reach * reach;
            var bestIdx = new int[MaxEyes];
            var bestD = new float[MaxEyes];
            for (int i = 0; i < _area.Length; i++)
            {
                if (_area[i] <= 0f) continue;
                Vector3 n = transform.TransformDirection(_nrm[i]).normalized;
                Vector3 p = transform.TransformPoint(_pos[i]) + n * 0.03f;
                for (int q = 0; q < MaxEyes; q++) { bestIdx[q] = -1; bestD[q] = float.MaxValue; }
                var kp = Key(p);
                for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!grid.TryGetValue(new Vector3Int(kp.x + dx, kp.y + dy, kp.z + dz), out var list)) continue;
                    foreach (int e in list)
                    {
                        Vector3 to = eyes[e] - p;
                        float d2 = to.sqrMagnitude;
                        if (d2 > r2 || Vector3.Dot(to, n) <= 0f) continue;   // too far, or behind the surface
                        // keep the MaxEyes nearest
                        int worst = 0;
                        for (int q = 1; q < MaxEyes; q++) if (bestD[q] > bestD[worst]) worst = q;
                        if (d2 < bestD[worst]) { bestD[worst] = d2; bestIdx[worst] = e; }
                    }
                }
                texels.Add(i);
                bool any = false;
                for (int q = 0; q < MaxEyes; q++)
                {
                    if (bestIdx[q] < 0) continue;
                    Vector3 to = eyes[bestIdx[q]] - p;
                    cmdList.Add(new RaycastCommand(p, to.normalized, qp, to.magnitude));
                    owners.Add(texels.Count - 1);
                    any = true;
                }
                if (!any) owners.Add(-(texels.Count)); // marker: no candidate eyes (handled below)
            }

            var reachable = new bool[texels.Count];
            if (cmdList.Count > 0)
            {
                var cmds = new NativeArray<RaycastCommand>(cmdList.ToArray(), Allocator.TempJob);
                var hits = new NativeArray<RaycastHit>(cmdList.Count, Allocator.TempJob);
                RaycastCommand.ScheduleBatch(cmds, hits, 256, 1).Complete();
                int c = 0;
                foreach (int o in owners)
                {
                    if (o < 0) continue;
                    if (hits[c].collider == null) reachable[o] = true;   // clear line of sight
                    c++;
                }
                cmds.Dispose();
                hits.Dispose();
            }
            for (int t = 0; t < texels.Count; t++)
            {
                if (reachable[t]) continue;
                _area[texels[t]] = 0f;
                OutOfReachTexels++;
            }
            RecomputeTotals();
        }

        void RecomputeTotals()
        {
            _initialTotal = 0f;
            for (int i = 0; i < _amount.Length; i++) _initialTotal += _amount[i] * _area[i];
            _remaining = _initialTotal;
            _counted = null;
        }

        // ------------------------------------------------------------------ cleaning
        /// <summary>
        /// Removes grime around a world-space point. 'strength' is grime units removed at the
        /// brush centre this frame. Texels facing away from the spray are skipped so thin parts
        /// are not cleaned through. Returns the grime volume removed.
        /// </summary>
        public float Clean(Vector3 worldPoint, Vector3 sprayDirWorld, float worldRadius, float strength)
        {
            if (_amount == null || strength <= 0f) return 0f;
            Vector3 p = transform.InverseTransformPoint(worldPoint);
            Vector3 dir = transform.InverseTransformDirection(sprayDirWorld).normalized;
            float r = worldRadius / Mathf.Max(1e-4f, transform.lossyScale.x);
            float r2 = r * r;
            int reach = Mathf.CeilToInt(r / _cellSize);
            Vector3 g = (p - _gridMin) / _cellSize;
            int cx = (int)g.x, cy = (int)g.y, cz = (int)g.z;
            float removed = 0f;

            for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(_dims.z - 1, cz + reach); z++)
            for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(_dims.y - 1, cy + reach); y++)
            for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(_dims.x - 1, cx + reach); x++)
            {
                int c = (z * _dims.y + y) * _dims.x + x;
                for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                {
                    int i = _cellItems[k];
                    float before = _amount[i];
                    if (before <= 0f) continue;
                    float d2 = (_pos[i] - p).sqrMagnitude;
                    if (d2 > r2) continue;
                    if (Vector3.Dot(_nrm[i], dir) > 0.25f) continue; // faces away from the nozzle
                    float f = 1f - d2 / r2;
                    float after = before - strength * (0.35f + 0.65f * f);
                    if (after < SnapToClean) after = 0f;
                    _amount[i] = after;
                    float vol = (before - after) * _area[i];
                    removed += vol;
                    _maskBytes[i] = (byte)(Mathf.Clamp01(after) * 255f);
                    _texDirty = true;
                }
            }
            _remaining -= removed;
            return removed;
        }

        int[] _counted;   // texels that count toward progress (for fast random picks)

        /// <summary>Picks a spot that still has grime (used by assistant drones).</summary>
        public bool TryGetDirtyPoint(out Vector3 worldPos, out Vector3 worldNormal)
        {
            if (_counted == null)
            {
                var list = new System.Collections.Generic.List<int>();
                for (int i = 0; i < _area.Length; i++) if (_area[i] > 0f) list.Add(i);
                _counted = list.ToArray();
            }
            worldPos = transform.position;
            worldNormal = Vector3.up;
            if (_counted.Length == 0) return false;
            int pick = -1;
            for (int tries = 0; tries < 80 && pick < 0; tries++)
            {
                int i = _counted[Random.Range(0, _counted.Length)];
                if (_amount[i] > 0.15f) pick = i;
            }
            if (pick < 0)   // late in the job: scan from a random start for any leftovers
            {
                int start = Random.Range(0, _counted.Length);
                for (int k = 0; k < _counted.Length && pick < 0; k++)
                {
                    int i = _counted[(start + k) % _counted.Length];
                    if (_amount[i] > 0f) pick = i;
                }
            }
            if (pick < 0) return false;
            worldPos = transform.TransformPoint(_pos[pick]);
            worldNormal = transform.TransformDirection(_nrm[pick]).normalized;
            return true;
        }

        /// <summary>Makes the remaining grime glow briefly so the last patches are easy to find.</summary>
        public void SetScan(float amount)
        {
            if (_material != null) _material.SetFloat(ScanId, Mathf.Clamp01(amount));
        }

        public void SetBrush(Vector3 worldPos, float worldRadius, Color color, bool visible)
        {
            if (_material == null) return;
            _material.SetVector(BrushPosId, transform.InverseTransformPoint(worldPos));
            _material.SetFloat(BrushRadiusId, worldRadius / Mathf.Max(1e-4f, transform.lossyScale.x));
            _material.SetColor(BrushColorId, color);
            _material.SetFloat(BrushOnId, visible ? 1f : 0f);
        }

        public void SetWetness(float w)
        {
            if (_material != null) _material.SetFloat(WetnessId, Mathf.Clamp01(w));
        }

        void LateUpdate()
        {
            if (!_texDirty) return;
            _texDirty = false;
            _mask.LoadRawTextureData(_maskBytes);
            _mask.Apply(false);
        }

        void OnDestroy()
        {
            if (_mask != null) Destroy(_mask);
            if (_material != null) Destroy(_material);
        }

        // ------------------------------------------------------------------ noise
        static float Hash3(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791 ^ seed * 2654435761u);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        static float Noise3(Vector3 p, int seed)
        {
            int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y), z0 = Mathf.FloorToInt(p.z);
            float fx = p.x - x0, fy = p.y - y0, fz = p.z - z0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float L(int ox, int oy, int oz) => Hash3(x0 + ox, y0 + oy, z0 + oz, seed);
            float x00 = Mathf.Lerp(L(0, 0, 0), L(1, 0, 0), fx), x10 = Mathf.Lerp(L(0, 1, 0), L(1, 1, 0), fx);
            float x01 = Mathf.Lerp(L(0, 0, 1), L(1, 0, 1), fx), x11 = Mathf.Lerp(L(0, 1, 1), L(1, 1, 1), fx);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, fy), Mathf.Lerp(x01, x11, fy), fz);
        }
    }
}
