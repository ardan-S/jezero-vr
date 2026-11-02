using UnityEngine;

namespace Jezero
{
    public sealed class TerrainTile : MonoBehaviour
    {
        public Material[] modes;
        public Renderer[] surfaces;
        public void SetMode(int mode)
        {
            if (modes == null || mode < 0 || mode >= modes.Length) return;
            foreach (var surface in surfaces) surface.sharedMaterial = modes[mode];
        }
    }
}
