using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// A layer added to the map by something other than the map itself: front lines, say. It has one
    /// mesh, drawn in each of the map's three copies. It belongs to the <see cref="WorldMapView"/>
    /// that made it and is destroyed with that map, after which it does nothing.
    /// </summary>
    public sealed class MapOverlay
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly List<GameObject> objects;
        bool visible;

        internal MapOverlay(Mesh mesh, Material material, List<GameObject> objects)
        {
            Mesh = mesh;
            Material = material;
            this.objects = objects;
        }

        public Mesh Mesh { get; }
        public Material Material { get; }

        /// <summary>False once the map that made this has been rebuilt or destroyed.</summary>
        public bool IsAlive => Mesh != null && Material != null;

        public bool Visible
        {
            get => visible;
            set
            {
                visible = value;
                foreach (GameObject item in objects)
                {
                    if (item != null && item.activeSelf != value) item.SetActive(value);
                }
            }
        }

        public Color Color
        {
            set
            {
                if (Material != null) Material.SetColor(ColorId, value);
            }
        }
    }
}
