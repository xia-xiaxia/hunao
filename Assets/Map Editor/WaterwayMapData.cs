using System;
using UnityEngine;

namespace MapEditor
{
    /// <summary>
    /// 可保存的地图数据。每个采样点用 0 表示土壤、1 表示水域。
    /// 编辑器预览、导出的地形和碰撞都读取这份数据。
    /// </summary>
    public sealed class WaterwayMapData : ScriptableObject
    {
        public enum PaintMode
        {
            Dig,
            FillSoil,
            MarkSpecialWall,
            MarkSpecialWater,
            EraseSpecialMark
        }

        public sealed class Snapshot
        {
            public readonly int Width;
            public readonly int Height;
            public readonly float SampleSize;
            public readonly float SampleSizeY;
            public readonly bool SmoothEdges;
            public readonly float EdgeSmoothing;
            public readonly byte[] Water;
            public readonly byte[] SpecialWalls;
            public readonly byte[] SpecialWater;

            public Snapshot(int width, int height, float sampleSize, float sampleSizeY,
                byte[] water, byte[] specialWalls, byte[] specialWater,
                bool smoothEdges = true, float edgeSmoothing = 0.65f)
            {
                Width = width;
                Height = height;
                SampleSize = sampleSize;
                SampleSizeY = sampleSizeY;
                SmoothEdges = smoothEdges;
                EdgeSmoothing = edgeSmoothing;
                Water = water;
                SpecialWalls = specialWalls;
                SpecialWater = specialWater;
            }
        }

        public const int MinimumSize = 32;
        public const int MaximumSize = 4096;
        private const float MinimumSampleSpacing = 0.005f;
        private const float MaximumSampleSpacing = 5f;

        [SerializeField] private int width = 256;
        [SerializeField] private int height = 160;
        // 相邻采样点在场景中的间距，用于把采样坐标换算成 Unity 世界单位。
        [SerializeField] private float sampleSize = 0.125f;
        // 旧地图没有这个字段，默认用横向间距，原有尺寸可以直接读取。
        [SerializeField, HideInInspector] private float sampleSizeY;
        [SerializeField, HideInInspector] private bool smoothEdges = true;
        [SerializeField, HideInInspector] private float edgeSmoothing = 0.65f;
        [SerializeField, HideInInspector] private byte[] water = Array.Empty<byte>();
        [SerializeField, HideInInspector] private byte[] specialWalls = Array.Empty<byte>();
        [SerializeField, HideInInspector] private byte[] specialWater = Array.Empty<byte>();

        public int Width => width;
        public int Height => height;
        public float SampleSize
        {
            get => sampleSize;
            set => sampleSize = ClampSampleSpacing(value);
        }
        public float SampleSizeY => sampleSizeY > 0f ? sampleSizeY : sampleSize;
        public Vector2 WorldSize => new Vector2(width * SampleSize, height * SampleSizeY);
        public bool SmoothEdges { get => smoothEdges; set => smoothEdges = value; }
        public float EdgeSmoothing { get => edgeSmoothing; set => edgeSmoothing = Mathf.Clamp01(value); }

        /// <summary>设置一条轴上的场景长度，锁定比例时两轴使用同一缩放倍率。</summary>
        public bool ResizeWorld(float length, bool horizontal, bool keepAspect)
        {
            if (length <= 0f || float.IsNaN(length) || float.IsInfinity(length))
                return false;

            float x = SampleSize;
            float y = SampleSizeY;
            if (keepAspect)
            {
                float scale = length / (horizontal ? WorldSize.x : WorldSize.y);
                float minScale = MinimumSampleSpacing / Mathf.Min(x, y);
                float maxScale = MaximumSampleSpacing / Mathf.Max(x, y);
                scale = Mathf.Clamp(scale, minScale, maxScale);
                x *= scale;
                y *= scale;
            }
            else if (horizontal)
                x = length / width;
            else
                y = length / height;

            x = ClampSampleSpacing(x);
            y = ClampSampleSpacing(y);
            if (Mathf.Approximately(x, SampleSize) && Mathf.Approximately(y, SampleSizeY))
                return false;

            SetSampleSpacing(x, y);
            return true;
        }

        /// <summary>改变采样点数量，并按最近邻重采样三种地图标记，保持地图世界尺寸不变。</summary>
        public bool ResizeSampling(int newWidth, int newHeight)
        {
            if (newWidth < MinimumSize || newWidth > MaximumSize ||
                newHeight < MinimumSize || newHeight > MaximumSize)
                throw new ArgumentOutOfRangeException(nameof(newWidth),
                    $"采样宽高必须在 {MinimumSize} 到 {MaximumSize} 之间。");
            if (newWidth == width && newHeight == height)
                return false;

            EnsureStorage();
            int oldWidth = width;
            int oldHeight = height;
            byte[] oldWater = water;
            byte[] oldSpecialWalls = specialWalls;
            byte[] oldSpecialWater = specialWater;
            var newWater = new byte[newWidth * newHeight];
            var newSpecialWalls = new byte[newWater.Length];
            var newSpecialWater = new byte[newWater.Length];

            for (int y = 0; y < newHeight; y++)
            for (int x = 0; x < newWidth; x++)
            {
                int sourceX = Mathf.Min(oldWidth - 1, (int)((x + 0.5f) * oldWidth / newWidth));
                int sourceY = Mathf.Min(oldHeight - 1, (int)((y + 0.5f) * oldHeight / newHeight));
                int sourceIndex = sourceY * oldWidth + sourceX;
                int destinationIndex = y * newWidth + x;
                newWater[destinationIndex] = oldWater[sourceIndex];
                newSpecialWalls[destinationIndex] = oldSpecialWalls[sourceIndex];
                newSpecialWater[destinationIndex] = oldSpecialWater[sourceIndex];
            }

            Vector2 worldSize = WorldSize;
            width = newWidth;
            height = newHeight;
            SetSampleSpacing(worldSize.x / newWidth, worldSize.y / newHeight);
            water = newWater;
            specialWalls = newSpecialWalls;
            specialWater = newSpecialWater;
            return true;
        }

        private static float ClampSampleSpacing(float value)
        {
            return Mathf.Clamp(value, MinimumSampleSpacing, MaximumSampleSpacing);
        }

        private void SetSampleSpacing(float x, float y)
        {
            sampleSize = x;
            sampleSizeY = y == x ? 0f : y;
        }

        private void OnEnable()
        {
            EnsureStorage();
        }

        public bool IsWater(int x, int y) => water[y * width + x] != 0;

        public bool IsSpecialWall(int x, int y) => specialWalls[y * width + x] != 0;
        public bool IsSpecialWater(int x, int y) => specialWater[y * width + x] != 0;

        public bool IsSpecialWallNear(Vector2 localPoint)
        {
            int centerX = Mathf.FloorToInt(localPoint.x / sampleSize);
            int centerY = Mathf.FloorToInt(localPoint.y / SampleSizeY);
            for (int offsetY = -1; offsetY <= 1; offsetY++)
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                int x = centerX + offsetX;
                int y = centerY + offsetY;
                if (x >= 0 && x < width && y >= 0 && y < height && IsSpecialWall(x, y))
                    return true;
            }
            return false;
        }

        public bool Paint(Vector2 start, Vector2 end, float radius, PaintMode mode)
        {
            EnsureStorage();

            // 只检查笔刷扫过的外接矩形，并把范围限制在地图内。
            int left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.x, end.x) - radius));
            int right = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(start.x, end.x) + radius));
            int bottom = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.y, end.y) - radius));
            int top = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(start.y, end.y) + radius));
            Vector2 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            float radiusSquared = radius * radius;
            bool changed = false;

            // 用采样点到整段鼠标轨迹的最短距离判断是否上色，快速拖动也能连成一笔。
            for (int y = bottom; y <= top; y++)
            for (int x = left; x <= right; x++)
            {
                int index = y * width + x;
                var fromStart = new Vector2(x + 0.5f, y + 0.5f) - start;
                if (lengthSquared > 0f)
                {
                    float nearest = Mathf.Clamp01(Vector2.Dot(fromStart, segment) / lengthSquared);
                    fromStart -= segment * nearest;
                }

                if (fromStart.sqrMagnitude > radiusSquared)
                    continue;

                bool isWater = water[index] != 0;
                switch (mode)
                {
                    case PaintMode.Dig:
                        changed |= SetMark(water, index, true);
                        changed |= SetMark(specialWalls, index, false);
                        break;
                    case PaintMode.FillSoil:
                        changed |= SetMark(water, index, false);
                        changed |= SetMark(specialWalls, index, false);
                        changed |= SetMark(specialWater, index, false);
                        break;
                    case PaintMode.MarkSpecialWall when !isWater:
                        changed |= SetMark(specialWalls, index, true);
                        break;
                    case PaintMode.MarkSpecialWall when isWater:
                        changed |= SetMark(specialWalls, index, false);
                        break;
                    case PaintMode.MarkSpecialWater when isWater:
                        changed |= SetMark(specialWater, index, true);
                        break;
                    case PaintMode.MarkSpecialWater when !isWater:
                        changed |= SetMark(specialWater, index, false);
                        break;
                    case PaintMode.EraseSpecialMark:
                        changed |= SetMark(specialWalls, index, false);
                        changed |= SetMark(specialWater, index, false);
                        break;
                }
            }

            return changed;
        }

        private static bool SetMark(byte[] mask, int index, bool value)
        {
            byte next = value ? (byte)1 : (byte)0;
            if (mask[index] == next)
                return false;
            mask[index] = next;
            return true;
        }

        public void CopyContentsFrom(WaterwayMapData other)
        {
            if (other == null)
                throw new ArgumentNullException(nameof(other));
            EnsureStorage();
            other.EnsureStorage();
            width = other.width;
            height = other.height;
            sampleSize = other.sampleSize;
            sampleSizeY = other.sampleSizeY;
            smoothEdges = other.smoothEdges;
            edgeSmoothing = other.edgeSmoothing;
            water = (byte[])other.water.Clone();
            specialWalls = (byte[])other.specialWalls.Clone();
            specialWater = (byte[])other.specialWater.Clone();
        }

        /// <summary>用色图分类结果替换地图采样数据。</summary>
        public void ImportColorMap(int newWidth, int newHeight, byte[] importedWater,
            byte[] importedSpecialWalls, byte[] importedSpecialWater)
        {
            if (newWidth < MinimumSize || newWidth > MaximumSize ||
                newHeight < MinimumSize || newHeight > MaximumSize)
                throw new ArgumentOutOfRangeException(nameof(newWidth),
                    $"导入地图宽高必须在 {MinimumSize} 到 {MaximumSize} 个采样点之间。");
            int length = newWidth * newHeight;
            if (importedWater == null || importedWater.Length != length ||
                importedSpecialWalls == null || importedSpecialWalls.Length != length ||
                importedSpecialWater == null || importedSpecialWater.Length != length)
                throw new ArgumentException("导入掩码尺寸与地图尺寸不一致。");

            Vector2 worldSize = WorldSize;
            bool useCustomAspect = sampleSizeY > 0f;
            width = newWidth;
            height = newHeight;
            // 默认跟随色图比例。已单独拉伸过的地图则沿用场景中的宽和高。
            float spacingX = ClampSampleSpacing(worldSize.x / newWidth);
            float spacingY = useCustomAspect ? ClampSampleSpacing(worldSize.y / newHeight) : spacingX;
            SetSampleSpacing(spacingX, spacingY);
            water = (byte[])importedWater.Clone();
            specialWalls = (byte[])importedSpecialWalls.Clone();
            specialWater = (byte[])importedSpecialWater.Clone();
        }

        public Snapshot CaptureSnapshot()
        {
            EnsureStorage();
            return new Snapshot(
                width,
                height,
                sampleSize,
                sampleSizeY,
                (byte[])water.Clone(),
                (byte[])specialWalls.Clone(),
                (byte[])specialWater.Clone(),
                smoothEdges,
                edgeSmoothing);
        }

        public void RestoreSnapshot(Snapshot snapshot)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            width = snapshot.Width;
            height = snapshot.Height;
            sampleSize = snapshot.SampleSize;
            sampleSizeY = snapshot.SampleSizeY;
            smoothEdges = snapshot.SmoothEdges;
            edgeSmoothing = snapshot.EdgeSmoothing;
            EnsureStorage();
            if (snapshot.Water.Length != water.Length ||
                snapshot.SpecialWalls.Length != water.Length || snapshot.SpecialWater.Length != water.Length)
                throw new ArgumentException("地图快照中的数据与记录尺寸不一致。", nameof(snapshot));
            water = (byte[])snapshot.Water.Clone();
            specialWalls = (byte[])snapshot.SpecialWalls.Clone();
            specialWater = (byte[])snapshot.SpecialWater.Clone();
        }

        public byte[] CopySpecialWallMask()
        {
            EnsureStorage();
            return (byte[])specialWalls.Clone();
        }

        public byte[] CopySpecialWaterMask()
        {
            EnsureStorage();
            return (byte[])specialWater.Clone();
        }

        private void EnsureStorage()
        {
            width = Mathf.Clamp(width, MinimumSize, MaximumSize);
            height = Mathf.Clamp(height, MinimumSize, MaximumSize);
            if (water == null || water.Length != width * height)
                water = new byte[width * height];
            if (specialWalls == null || specialWalls.Length != water.Length)
                specialWalls = new byte[water.Length];
            if (specialWater == null || specialWater.Length != water.Length)
                specialWater = new byte[water.Length];
        }
    }
}
