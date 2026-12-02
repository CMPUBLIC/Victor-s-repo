using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Generates walk-on scaffolding that hugs whatever machine is in the bay.
    ///
    /// The bay is sampled on a grid, one layer every <see cref="LevelHeight"/> metres. A deck
    /// cell is placed where the plank and a person's headroom are clear of the machine and the
    /// machine's surface is within arm's reach. Open sides get guard rails (sides facing the
    /// machine stay open so you can work), every deck cluster gets a ladder through a hatch
    /// from the level below, and anything that can't be reached is dropped.
    /// </summary>
    public class ScaffoldBuilder : MonoBehaviour
    {
        public const float Cell = 1.25f;
        public const float LevelHeight = 2.4f;
        public const float DeckThickness = 0.08f;
        public const float RailHeight = 1.1f;
        const float Pad = 3.75f;          // how far beyond the machine's footprint to sample
        const float WorkDistance = 2.3f;  // machine must be this close to a deck's torso point
        const int ScaffoldLayer = 2;      // Ignore Raycast: blocks walking, not spraying

        /// <summary>Eye positions the player can stand at (used for reach culling).</summary>
        public readonly List<Vector3> Eyes = new List<Vector3>();
        public int DeckCount { get; private set; }
        public int LadderCount { get; private set; }
        public int Levels { get; private set; }

        static readonly Color32 GrateCol = new Color32(46, 52, 60, 255);
        static readonly Color32 SteelCol = new Color32(150, 160, 172, 255);
        static readonly Color32 YellowCol = new Color32(214, 168, 34, 255);
        static readonly Color32 DarkCol = new Color32(30, 34, 40, 255);

        Vector3 _origin;
        readonly HashSet<Vector2Int> _railCorners = new HashSet<Vector2Int>();
        int _nx, _nz;
        bool[,,] _deck, _blocked, _hole;
        readonly List<(int i, int j, int k, Vector2Int outward, Vector2Int exit)> _ladders = new List<(int, int, int, Vector2Int, Vector2Int)>();

        public static ScaffoldBuilder Build(GrimeSurface surface, Material material, Transform parent)
        {
            var go = new GameObject("Scaffolding");
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var sb = go.AddComponent<ScaffoldBuilder>();
            sb.Generate(surface, material);
            return sb;
        }

        Vector3 CellCenter(int i, int j, float y) => new Vector3(_origin.x + (i + 0.5f) * Cell, y, _origin.z + (j + 0.5f) * Cell);
        bool In(int i, int j) => i >= 0 && j >= 0 && i < _nx && j < _nz;

        static readonly Vector2Int[] Dirs = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };

        void Generate(GrimeSurface surface, Material material)
        {
            Physics.SyncTransforms();
            Bounds b = surface.Renderer.bounds;
            float floorY = b.min.y;
            _origin = new Vector3(b.min.x - Pad, floorY, b.min.z - Pad);
            _nx = Mathf.CeilToInt((b.size.x + Pad * 2f) / Cell);
            _nz = Mathf.CeilToInt((b.size.z + Pad * 2f) / Cell);
            Levels = 0;
            for (float y = LevelHeight; y <= b.size.y - 0.6f; y += LevelHeight) Levels++;

            _deck = new bool[Levels + 1, _nx, _nz];
            _blocked = new bool[Levels + 1, _nx, _nz];
            _hole = new bool[Levels + 1, _nx, _nz];
            int mask = Physics.DefaultRaycastLayers;
            Vector3 plankHalf = new Vector3(Cell * 0.5f - 0.02f, DeckThickness * 0.5f + 0.02f, Cell * 0.5f - 0.02f);
            Vector3 headHalf = new Vector3(Cell * 0.5f - 0.12f, 0.9f, Cell * 0.5f - 0.12f);

            for (int k = 0; k <= Levels; k++)
            {
                float y = floorY + k * LevelHeight;
                for (int i = 0; i < _nx; i++)
                for (int j = 0; j < _nz; j++)
                {
                    Vector3 c = CellCenter(i, j, y);
                    bool headroomBlocked = Physics.CheckBox(c + Vector3.up * 1.0f, headHalf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                    if (k == 0)
                    {
                        _deck[0, i, j] = !headroomBlocked;   // the hangar floor
                        _blocked[0, i, j] = headroomBlocked;
                        continue;
                    }
                    bool plankBlocked = Physics.CheckBox(c - Vector3.up * (DeckThickness * 0.5f), plankHalf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                    bool blocked = plankBlocked || headroomBlocked;
                    _blocked[k, i, j] = blocked;
                    if (blocked) continue;
                    _deck[k, i, j] = surface.DistanceToSurface(c + Vector3.up * 1.0f, WorkDistance) <= WorkDistance;
                }
            }

            // widen each deck ring by one cell where there's room, so platforms join into walkways
            for (int k = 1; k <= Levels; k++)
            {
                var grow = new List<Vector2Int>();
                for (int i = 0; i < _nx; i++)
                for (int j = 0; j < _nz; j++)
                {
                    if (_deck[k, i, j] || _blocked[k, i, j]) continue;
                    int around = 0;
                    foreach (var d in Dirs)
                    {
                        int ni = i + d.x, nj = j + d.y;
                        if (In(ni, nj) && _deck[k, ni, nj]) around++;
                    }
                    if (around >= 2 || (around == 1 && surface.DistanceToSurface(CellCenter(i, j, floorY + k * LevelHeight) + Vector3.up, WorkDistance + Cell) <= WorkDistance + Cell))
                        grow.Add(new Vector2Int(i, j));
                }
                foreach (var g in grow) _deck[k, g.x, g.y] = true;
            }

            ConnectLevels();
            BuildGeometry(material, floorY);
            CollectEyes(floorY);
        }

        // ------------------------------------------------------------------ connectivity
        void ConnectLevels()
        {
            var reachable = new bool[Levels + 1, _nx, _nz];
            for (int i = 0; i < _nx; i++)
            for (int j = 0; j < _nz; j++)
                reachable[0, i, j] = _deck[0, i, j];

            for (int k = 1; k <= Levels; k++)
            {
                var seen = new bool[_nx, _nz];
                for (int i = 0; i < _nx; i++)
                for (int j = 0; j < _nz; j++)
                {
                    if (!_deck[k, i, j] || seen[i, j]) continue;
                    var cluster = Flood(k, i, j, seen);
                    if (cluster.Count < 2) { _deck[k, i, j] = false; continue; }

                    // candidates: an outer edge for the ladder, walkable below, a deck neighbour to step onto
                    var cands = new List<(Vector2Int c, Vector2Int outward, Vector2Int exit)>();
                    foreach (var c in cluster)
                    {
                        if (!reachable[k - 1, c.x, c.y]) continue;
                        Vector2Int outward = default, exit = default;
                        bool hasOut = false, hasExit = false;
                        foreach (var d in Dirs)
                        {
                            var n = c + d;
                            if (!hasOut && IsOpenSide(k, n)) { outward = d; hasOut = true; }
                            if (!hasExit && In(n.x, n.y) && _deck[k, n.x, n.y] && !_hole[k, n.x, n.y]) { exit = d; hasExit = true; }
                        }
                        if (hasOut && hasExit) cands.Add((c, outward, exit));
                    }
                    if (cands.Count == 0)
                    {
                        foreach (var c in cluster) _deck[k, c.x, c.y] = false; // unreachable, drop it
                        continue;
                    }
                    int want = Mathf.Clamp(cluster.Count / 45 + 1, 1, 4);
                    var chosen = new List<Vector2Int>();
                    for (int w = 0; w < want; w++)
                    {
                        int best = -1; float bestScore = -1f;
                        for (int q = 0; q < cands.Count; q++)
                        {
                            float score = float.MaxValue;
                            foreach (var ch in chosen) score = Mathf.Min(score, (cands[q].c - ch).sqrMagnitude);
                            if (chosen.Count == 0) score = -cands[q].c.y + q * 0.0001f; // first ladder: front-most
                            if (best < 0 || score > bestScore) { best = q; bestScore = score; }
                        }
                        if (best < 0 || (chosen.Count > 0 && bestScore < 16f)) break;
                        var pick = cands[best];
                        if (_hole[k, pick.exit.x + pick.c.x, pick.exit.y + pick.c.y]) continue;
                        chosen.Add(pick.c);
                        _hole[k, pick.c.x, pick.c.y] = true;
                        _ladders.Add((pick.c.x, pick.c.y, k, pick.outward, pick.exit));
                        cands.RemoveAt(best);
                    }
                    foreach (var c in cluster)
                        if (!_hole[k, c.x, c.y]) reachable[k, c.x, c.y] = true;
                }
            }
            for (int k = 1; k <= Levels; k++)
            for (int i = 0; i < _nx; i++)
            for (int j = 0; j < _nz; j++)
                if (_deck[k, i, j] && !_hole[k, i, j] && !reachable[k, i, j]) _deck[k, i, j] = false;
        }

        List<Vector2Int> Flood(int k, int si, int sj, bool[,] seen)
        {
            var list = new List<Vector2Int>();
            var stack = new Stack<Vector2Int>();
            stack.Push(new Vector2Int(si, sj));
            seen[si, sj] = true;
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                list.Add(c);
                foreach (var d in Dirs)
                {
                    var n = c + d;
                    if (!In(n.x, n.y) || seen[n.x, n.y] || !_deck[k, n.x, n.y]) continue;
                    seen[n.x, n.y] = true;
                    stack.Push(n);
                }
            }
            return list;
        }

        /// <summary>True where a deck edge faces open air (needs a rail), not the machine.</summary>
        bool IsOpenSide(int k, Vector2Int n)
        {
            if (!In(n.x, n.y)) return true;
            return !_deck[k, n.x, n.y] && !_blocked[k, n.x, n.y];
        }

        // ------------------------------------------------------------------ geometry
        void BuildGeometry(Material material, float floorY)
        {
            var mb = new MeshBuilder();
            var colliders = new GameObject("Colliders");
            colliders.transform.SetParent(transform, false);
            colliders.layer = ScaffoldLayer;
            var posts = new HashSet<Vector2Int>();
            var postTop = new Dictionary<Vector2Int, float>();

            for (int k = 1; k <= Levels; k++)
            {
                float y = floorY + k * LevelHeight;
                for (int i = 0; i < _nx; i++)
                for (int j = 0; j < _nz; j++)
                {
                    if (!_deck[k, i, j]) continue;
                    Vector3 c = CellCenter(i, j, y);
                    bool hole = _hole[k, i, j];
                    if (!hole)
                    {
                        DeckCount++;
                        mb.Box(c - Vector3.up * DeckThickness * 0.5f, new Vector3(Cell - 0.03f, DeckThickness, Cell - 0.03f), Quaternion.identity, GrateCol);
                        for (int s = -1; s <= 1; s += 2)   // grating bearers underneath
                            mb.Box(c + new Vector3(s * Cell * 0.3f, -DeckThickness - 0.04f, 0f), new Vector3(0.05f, 0.08f, Cell), Quaternion.identity, DarkCol);
                        var bc = colliders.AddComponent<BoxCollider>();
                        bc.center = c - Vector3.up * DeckThickness * 0.5f;
                        bc.size = new Vector3(Cell, DeckThickness, Cell);
                    }
                    else
                    {
                        // hatch frame around the ladder opening
                        foreach (var d in Dirs)
                        {
                            Vector3 e = c + new Vector3(d.x, 0, d.y) * (Cell * 0.5f - 0.04f) - Vector3.up * 0.04f;
                            Vector3 sz = d.x != 0 ? new Vector3(0.08f, 0.08f, Cell) : new Vector3(Cell, 0.08f, 0.08f);
                            mb.Box(e, sz, Quaternion.identity, YellowCol);
                        }
                    }

                    // rails on open sides (except the ladder side of a hatch)
                    foreach (var d in Dirs)
                    {
                        var n = new Vector2Int(i, j) + d;
                        if (!IsOpenSide(k, n)) continue;
                        if (hole && IsLadderSide(i, j, k, d))
                        {
                            // no rail where the ladder comes up, but keep people from walking off it
                            Vector3 e = c + new Vector3(d.x, 0, d.y) * (Cell * 0.5f - 0.05f) + Vector3.up * (RailHeight * 0.5f + 0.1f);
                            var guard = colliders.AddComponent<BoxCollider>();
                            guard.center = e;
                            guard.size = d.x != 0 ? new Vector3(0.1f, RailHeight + 0.2f, Cell) : new Vector3(Cell, RailHeight + 0.2f, 0.1f);
                            continue;
                        }
                        Rail(mb, colliders, c, d, y);
                        // remember the edge's two grid corners: they always get a post
                        int ax = d.x == 1 ? i + 1 : i, az = d.y == 1 ? j + 1 : j;
                        _railCorners.Add(new Vector2Int(ax, az));
                        _railCorners.Add(d.x != 0 ? new Vector2Int(ax, az + 1) : new Vector2Int(ax + 1, az));
                    }
                    // standards (posts) at the cell corners
                    for (int ci = 0; ci <= 1; ci++)
                    for (int cj = 0; cj <= 1; cj++)
                    {
                        var corner = new Vector2Int(i + ci, j + cj);
                        posts.Add(corner);
                        postTop[corner] = Mathf.Max(postTop.TryGetValue(corner, out float t) ? t : 0f, y + RailHeight);
                    }
                }
            }

            // posts run down to whatever is beneath them (floor or the machine)
            foreach (var corner in posts)
            {
                // posts at every railing corner, every other grid corner inside
                if (!_railCorners.Contains(corner) && (corner.x % 2 != 0 || corner.y % 2 != 0)) continue;
                Vector3 top = new Vector3(_origin.x + corner.x * Cell, postTop[corner], _origin.z + corner.y * Cell);
                float bottom = floorY;
                if (Physics.Raycast(top - Vector3.up * (RailHeight + 0.15f), Vector3.down, out RaycastHit hit, top.y - floorY,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    bottom = hit.point.y;
                mb.Cylinder(new Vector3(top.x, bottom, top.z), top, 0.03f, SteelCol);
                mb.Box(new Vector3(top.x, bottom + 0.01f, top.z), new Vector3(0.16f, 0.02f, 0.16f), Quaternion.identity, DarkCol); // base plate
            }

            foreach (var l in _ladders) BuildLadder(mb, l.i, l.j, l.k, l.outward, l.exit, floorY);
            LadderCount = _ladders.Count;

            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = mb.ToMesh("ScaffoldMesh");
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
        }

        bool IsLadderSide(int i, int j, int k, Vector2Int d)
        {
            foreach (var l in _ladders)
                if (l.i == i && l.j == j && l.k == k && l.outward == d) return true;
            return false;
        }

        void Rail(MeshBuilder mb, GameObject colliders, Vector3 c, Vector2Int d, float y)
        {
            Vector3 dir = new Vector3(d.x, 0, d.y);
            Vector3 along = new Vector3(d.y, 0, d.x);
            Vector3 mid = c + dir * (Cell * 0.5f - 0.05f);
            Vector3 a = mid - along * Cell * 0.5f, b = mid + along * Cell * 0.5f;
            mb.Cylinder(a + Vector3.up * RailHeight, b + Vector3.up * RailHeight, 0.025f, YellowCol);
            mb.Cylinder(a + Vector3.up * 0.55f, b + Vector3.up * 0.55f, 0.02f, SteelCol);
            mb.Box(mid + Vector3.up * 0.08f, d.x != 0 ? new Vector3(0.025f, 0.16f, Cell) : new Vector3(Cell, 0.16f, 0.025f), Quaternion.identity, YellowCol);
            var bc = colliders.AddComponent<BoxCollider>();
            bc.center = mid + Vector3.up * (RailHeight * 0.5f + 0.1f);
            bc.size = d.x != 0 ? new Vector3(0.1f, RailHeight + 0.2f, Cell) : new Vector3(Cell, RailHeight + 0.2f, 0.1f);
        }

        void BuildLadder(MeshBuilder mb, int i, int j, int k, Vector2Int outward, Vector2Int exit, float floorY)
        {
            float top = floorY + k * LevelHeight;
            float bottom = floorY + (k - 1) * LevelHeight;
            Vector3 c = CellCenter(i, j, 0f);
            Vector3 o = new Vector3(outward.x, 0, outward.y);
            Vector3 along = new Vector3(outward.y, 0, outward.x);
            Vector3 line = c + o * (Cell * 0.5f - 0.18f);     // ladder sits just inside the open edge
            float upTo = top + RailHeight;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 side = line + along * 0.24f * s;
                mb.Cylinder(new Vector3(side.x, bottom, side.z), new Vector3(side.x, upTo, side.z), 0.028f, YellowCol);
            }
            for (float y = bottom + 0.3f; y < upTo - 0.05f; y += 0.3f)
                mb.Cylinder(new Vector3(line.x, y, line.z) - along * 0.24f, new Vector3(line.x, y, line.z) + along * 0.24f, 0.018f, SteelCol);
            // safety hoops above the deck
            for (float y = top + 0.4f; y < upTo; y += 0.5f)
            {
                Vector3 h0 = new Vector3(line.x, y, line.z) - along * 0.3f, h1 = h0 + along * 0.6f;
                mb.Cylinder(h0, h0 + o * 0.35f, 0.015f, YellowCol);
                mb.Cylinder(h1, h1 + o * 0.35f, 0.015f, YellowCol);
                mb.Cylinder(h0 + o * 0.35f, h1 + o * 0.35f, 0.015f, YellowCol);
            }

            var go = new GameObject($"Ladder_L{k}_{i}_{j}");
            go.layer = ScaffoldLayer;
            go.transform.SetParent(transform, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(c.x, (bottom + upTo) * 0.5f, c.z);
            bc.size = new Vector3(Cell * 0.9f, upTo - bottom, Cell * 0.9f);
            var ladder = go.AddComponent<Ladder>();
            ladder.toClimber = -o;
            ladder.exitDir = new Vector3(exit.x, 0, exit.y);
            ladder.bottomY = bottom;
            ladder.topY = top;
            ladder.linePoint = line - o * 0.32f;
        }

        void CollectEyes(float floorY)
        {
            Eyes.Clear();
            for (int k = 0; k <= Levels; k++)
            for (int i = 0; i < _nx; i++)
            for (int j = 0; j < _nz; j++)
            {
                if (!_deck[k, i, j] || _hole[k, i, j]) continue;
                Vector3 c = CellCenter(i, j, floorY + k * LevelHeight);
                Eyes.Add(c + Vector3.up * 1.6f);
                if (k == 0) Eyes.Add(c + Vector3.up * 0.9f);   // crouch-height on the floor for low parts
            }
        }
    }
}
