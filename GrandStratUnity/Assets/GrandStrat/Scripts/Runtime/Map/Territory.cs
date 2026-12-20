using System;
using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Who holds each province right now.
    ///
    /// Provinces are the smallest pieces of land that can change hands, and a country's territory is
    /// simply the provinces it owns. Everything about a country's shape (its outline, its neighbours,
    /// its area, where its name fits) is worked out from that, so it follows the provinces as they
    /// are taken and lost. Change ownership with <see cref="SetOwner"/>; listen to
    /// <see cref="OwnerChanged"/> to react.
    /// </summary>
    public sealed class Territory
    {
        readonly MapGeometry geometry;
        readonly int[] startOwners;
        readonly int[] owners;
        readonly double[] areas;
        readonly List<int>[] provincesByCountry;

        // Scratch space for the searches below.
        readonly List<int> arcScratch = new List<int>();
        readonly Queue<int> queue = new Queue<int>();
        readonly int[] visitStamp;
        int stamp;

        /// <summary>Raised after a province changes hands: province, previous owner, new owner.</summary>
        public event Action<int, int, int> OwnerChanged;

        /// <param name="startOwners">The country index that owns each province at the start.</param>
        /// <param name="areasKm2">Each province's area, or null if areas aren't needed.</param>
        public Territory(MapGeometry geometry, int countryCount, IReadOnlyList<int> startOwners, IReadOnlyList<double> areasKm2 = null)
        {
            if (geometry == null) throw new ArgumentNullException(nameof(geometry));
            if (startOwners == null) throw new ArgumentNullException(nameof(startOwners));
            if (startOwners.Count != geometry.ProvinceCount)
            {
                throw new ArgumentException(
                    $"There are {geometry.ProvinceCount} province shapes but {startOwners.Count} owners.", nameof(startOwners));
            }

            this.geometry = geometry;
            CountryCount = countryCount;
            int count = geometry.ProvinceCount;
            this.startOwners = new int[count];
            owners = new int[count];
            areas = new double[count];
            visitStamp = new int[count];
            provincesByCountry = new List<int>[countryCount];
            for (int c = 0; c < countryCount; c++) provincesByCountry[c] = new List<int>();

            for (int p = 0; p < count; p++)
            {
                int owner = startOwners[p];
                if (owner < 0 || owner >= countryCount)
                {
                    throw new ArgumentOutOfRangeException(nameof(startOwners), $"Province {p} is owned by country {owner}, which doesn't exist.");
                }

                this.startOwners[p] = owners[p] = owner;
                provincesByCountry[owner].Add(p);
                if (areasKm2 != null && p < areasKm2.Count) areas[p] = areasKm2[p];
            }
        }

        public MapGeometry Geometry => geometry;
        public int ProvinceCount => owners.Length;
        public int CountryCount { get; }

        /// <summary>Goes up by one every time a province changes hands. Handy for knowing when a cached result is stale.</summary>
        public int Version { get; private set; }

        /// <summary>The country that holds a province now.</summary>
        public int OwnerOf(int province)
        {
            return owners[province];
        }

        /// <summary>The country that held a province at the start.</summary>
        public int StartOwnerOf(int province)
        {
            return startOwners[province];
        }

        /// <summary>True when a province is held by a country other than the one it started with.</summary>
        public bool IsOccupied(int province)
        {
            return owners[province] != startOwners[province];
        }

        /// <summary>The provinces a country holds, in ascending order.</summary>
        public IReadOnlyList<int> ProvincesOf(int country)
        {
            return provincesByCountry[country];
        }

        public double AreaOfProvince(int province)
        {
            return areas[province];
        }

        /// <summary>The total area of the provinces a country holds, in square kilometres.</summary>
        public double AreaOf(int country)
        {
            double total = 0;
            foreach (int province in provincesByCountry[country]) total += areas[province];
            return total;
        }

        /// <summary>Gives a province to a country. Returns false when that country already holds it.</summary>
        public bool SetOwner(int province, int country)
        {
            if (province < 0 || province >= owners.Length) throw new ArgumentOutOfRangeException(nameof(province));
            if (country < 0 || country >= CountryCount) throw new ArgumentOutOfRangeException(nameof(country));

            int previous = owners[province];
            if (previous == country) return false;

            provincesByCountry[previous].Remove(province);
            List<int> gained = provincesByCountry[country];
            int at = gained.BinarySearch(province);
            gained.Insert(at < 0 ? ~at : at, province);
            owners[province] = country;
            Version++;

            OwnerChanged?.Invoke(province, previous, country);
            return true;
        }

        /// <summary>Hands every province back to the country it started with.</summary>
        public void Reset()
        {
            for (int p = 0; p < owners.Length; p++) SetOwner(p, startOwners[p]);
        }

        /// <summary>True where an arc currently separates two different countries.</summary>
        public bool IsCountryBorder(in ArcInfo arc)
        {
            return arc.right >= 0 && owners[arc.left] != owners[arc.right];
        }

        /// <summary>Fills <paramref name="results"/> with the provinces that share a border with a province, in ascending order.</summary>
        public void GetNeighborProvinces(int province, List<int> results)
        {
            results.Clear();
            arcScratch.Clear();
            geometry.GetProvinceArcs(province, arcScratch);
            foreach (int arcIndex in arcScratch)
            {
                int other = geometry.Arcs[arcIndex].Other(province);
                if (other >= 0 && !results.Contains(other)) results.Add(other);
            }

            results.Sort();
        }

        /// <summary>Fills <paramref name="results"/> with the countries a country shares a land border with now, in ascending order.</summary>
        public void GetNeighbors(int country, List<int> results)
        {
            results.Clear();
            foreach (int province in provincesByCountry[country])
            {
                arcScratch.Clear();
                geometry.GetProvinceArcs(province, arcScratch);
                foreach (int arcIndex in arcScratch)
                {
                    int other = geometry.Arcs[arcIndex].Other(province);
                    if (other < 0) continue;
                    int owner = owners[other];
                    if (owner != country && !results.Contains(owner)) results.Add(owner);
                }
            }

            results.Sort();
        }

        /// <summary>
        /// Finds a stretch of a country's land along the horizontal line at <paramref name="y"/>:
        /// the stretch containing <paramref name="preferX"/> if there is one, otherwise the widest.
        /// Borders between the country's own provinces don't interrupt a stretch.
        /// </summary>
        /// <param name="crossings">Scratch list, so repeated calls don't allocate.</param>
        public bool TryGetRowSpan(int country, float y, float preferX, List<float> crossings, out float left, out float right)
        {
            crossings.Clear();
            Vector2[] points = geometry.ArcPoints;

            foreach (int province in provincesByCountry[country])
            {
                ProvinceShape shape = geometry.Provinces[province];
                if (y < shape.bounds.yMin || y > shape.bounds.yMax) continue;

                for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
                {
                    PolygonInfo polygon = geometry.Polygons[p];
                    if (y < polygon.bounds.yMin || y > polygon.bounds.yMax) continue;

                    for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                    {
                        RingInfo ring = geometry.Rings[r];
                        for (int a = ring.firstArcRef; a < ring.firstArcRef + ring.arcRefCount; a++)
                        {
                            ArcInfo arc = geometry.Arcs[MapGeometry.ArcIndex(geometry.ArcRefs[a])];

                            // Only the country's outer edge counts: skip borders between two of its own provinces.
                            int other = arc.Other(province);
                            if (other >= 0 && owners[other] == country) continue;

                            int end = arc.firstPoint + arc.pointCount - 1;
                            for (int i = arc.firstPoint; i < end; i++)
                            {
                                Vector2 from = points[i];
                                Vector2 to = points[i + 1];
                                if ((from.y > y) != (to.y > y))
                                {
                                    crossings.Add((to.x - from.x) * (y - from.y) / (to.y - from.y) + from.x);
                                }
                            }
                        }
                    }
                }
            }

            return MapPicker.SelectSpan(crossings, preferX, out left, out right);
        }

        /// <summary>
        /// The area to show when looking at a country: its largest connected block of provinces, plus
        /// any of its other provinces that sit close by. Far-flung possessions are left out, so
        /// framing France shows France rather than everything from Guiana to Réunion.
        /// Returns false for a country that holds no land.
        /// </summary>
        public bool TryGetFocusBounds(int country, out Rect bounds)
        {
            bounds = default;
            List<int> held = provincesByCountry[country];
            if (held.Count == 0) return false;

            // Find the connected block with the most land.
            stamp++;
            int bestStart = -1;
            double bestArea = -1;
            foreach (int start in held)
            {
                if (visitStamp[start] == stamp) continue;

                double area = 0;
                visitStamp[start] = stamp;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int province = queue.Dequeue();
                    area += BlockWeight(province);
                    arcScratch.Clear();
                    geometry.GetProvinceArcs(province, arcScratch);
                    foreach (int arcIndex in arcScratch)
                    {
                        int other = geometry.Arcs[arcIndex].Other(province);
                        if (other < 0 || owners[other] != country || visitStamp[other] == stamp) continue;
                        visitStamp[other] = stamp;
                        queue.Enqueue(other);
                    }
                }

                if (area > bestArea)
                {
                    bestArea = area;
                    bestStart = start;
                }
            }

            // Walk that block again to measure it.
            stamp++;
            bool any = false;
            visitStamp[bestStart] = stamp;
            queue.Enqueue(bestStart);
            while (queue.Count > 0)
            {
                int province = queue.Dequeue();
                Encapsulate(ref bounds, ref any, MainlandBounds(province));
                arcScratch.Clear();
                geometry.GetProvinceArcs(province, arcScratch);
                foreach (int arcIndex in arcScratch)
                {
                    int other = geometry.Arcs[arcIndex].Other(province);
                    if (other < 0 || owners[other] != country || visitStamp[other] == stamp) continue;
                    visitStamp[other] = stamp;
                    queue.Enqueue(other);
                }
            }

            // Pull in the country's other provinces that lie near the block: offshore islands and the like.
            const float reach = 0.35f;
            Rect nearby = Rect.MinMaxRect(
                bounds.xMin - bounds.width * reach, bounds.yMin - bounds.height * reach,
                bounds.xMax + bounds.width * reach, bounds.yMax + bounds.height * reach);
            Rect grown = bounds;
            foreach (int province in held)
            {
                if (visitStamp[province] == stamp) continue;
                Rect piece = MainlandBounds(province);
                if (nearby.Contains(piece.center)) Encapsulate(ref grown, ref any, piece);
            }

            bounds = grown;
            return true;
        }

        double BlockWeight(int province)
        {
            // Without areas, fall back to the size of the shape on the map.
            return areas[province] > 0 ? areas[province] : geometry.Polygons[geometry.Provinces[province].largestPolygon].area;
        }

        Rect MainlandBounds(int province)
        {
            return geometry.Polygons[geometry.Provinces[province].largestPolygon].bounds;
        }

        static void Encapsulate(ref Rect bounds, ref bool any, Rect piece)
        {
            if (!any)
            {
                bounds = piece;
                any = true;
                return;
            }

            bounds = Rect.MinMaxRect(
                Mathf.Min(bounds.xMin, piece.xMin), Mathf.Min(bounds.yMin, piece.yMin),
                Mathf.Max(bounds.xMax, piece.xMax), Mathf.Max(bounds.yMax, piece.yMax));
        }
    }
}
