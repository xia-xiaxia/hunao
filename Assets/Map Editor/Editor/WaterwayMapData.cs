using System;
using UnityEngine;

namespace MapEditor
{
    /// <summary>
    /// The editor's durable source of truth. Each sample represents
    /// ground (0) or water (1) at a point on the map.
    /// </summary>
    public sealed class WaterwayMapData : ScriptableObject
    {
        internal const int MinimumSize = 32;
        internal const int MaximumSize = 512;

        [SerializeField] private int width = 256;
        [SerializeField] private int height = 160;
        [SerializeField] private float sampleSize = 0.125f;
        [SerializeField, HideInInspector] private byte[] water = Array.Empty<byte>();

        public int Width => width;
        public int Height => height;
        internal float SampleSize
        {
            get => sampleSize;
            set => sampleSize = Mathf.Clamp(value, 0.05f, 5f);
        }

        private void OnEnable()
        {
            EnsureStorage();
        }

        internal bool IsWater(int x, int y) => water[y * width + x] != 0;

        internal bool Paint(Vector2 start, Vector2 end, float radius, bool dig)
        {
            EnsureStorage();

            int left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.x, end.x) - radius));
            int right = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(start.x, end.x) + radius));
            int bottom = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.y, end.y) - radius));
            int top = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(start.y, end.y) + radius));
            Vector2 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            float radiusSquared = radius * radius;
            byte target = dig ? (byte)1 : (byte)0;
            bool changed = false;

            // Measure distance to the whole mouse segment to avoid gaps
            // when mouse events arrive less frequently.
            for (int y = bottom; y <= top; y++)
            for (int x = left; x <= right; x++)
            {
                int index = y * width + x;
                if (water[index] == target)
                    continue;

                var fromStart = new Vector2(x + 0.5f, y + 0.5f) - start;
                if (lengthSquared > 0f)
                {
                    float nearest = Mathf.Clamp01(Vector2.Dot(fromStart, segment) / lengthSquared);
                    fromStart -= segment * nearest;
                }

                if (fromStart.sqrMagnitude > radiusSquared)
                    continue;

                water[index] = target;
                changed = true;
            }

            return changed;
        }

        internal byte[] CopyWaterMask()
        {
            EnsureStorage();
            return (byte[])water.Clone();
        }

        internal void RestoreWaterMask(byte[] snapshot)
        {
            EnsureStorage();
            if (snapshot == null || snapshot.Length != water.Length)
                throw new ArgumentException("Water mask must match the map dimensions.", nameof(snapshot));
            water = (byte[])snapshot.Clone();
        }

        private void EnsureStorage()
        {
            width = Mathf.Clamp(width, MinimumSize, MaximumSize);
            height = Mathf.Clamp(height, MinimumSize, MaximumSize);
            if (water == null || water.Length != width * height)
                water = new byte[width * height];
        }
    }
}
