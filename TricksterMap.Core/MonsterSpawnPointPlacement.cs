using System;
using System.Collections.Generic;
using System.Linq;
using TricksterMap.Data;

namespace TricksterMap
{
    public sealed class MonsterSpawnPointPlacement
    {
        public const int MonsterPointLimit = 1024;
        private const int NativeCollisionStep = 16;
        private readonly ConfigLayer collision;
        private readonly int columns, rows, maxX, maxY;
        private readonly HashSet<int> occupied = new HashSet<int>();
        private readonly RangeObject[] portalRanges;
        public int AvailableCells { get; }
        public int MaximumCount { get; }

        public MonsterSpawnPointPlacement(MapDataInfo map, ConfigLayer collision)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (collision == null || collision.Type != 1 || collision.BppX <= 0 || collision.BppY <= 0 ||
                collision.X <= 0 || collision.Y <= 0 || collision.Data == null ||
                (long)collision.X * collision.Y != collision.Data.Length ||
                map.MapSizeX < 0 || map.MapSizeY < 0 || !map.ConfigLayers.Contains(collision))
                throw new ArgumentException("A valid collision layer from the current map is required.", nameof(collision));

            this.collision = collision;
            maxX = Math.Min(map.MapSizeX, short.MaxValue);
            maxY = Math.Min(map.MapSizeY, short.MaxValue);
            columns = Math.Min(collision.X, maxX / collision.BppX + 1);
            rows = Math.Min(collision.Y, maxY / collision.BppY + 1);
            // The legacy range model names the second disk field Id. The native
            // server uses that field as Type, with 1 marking a portal.
            portalRanges = map.RangeObjects.Where(range => range.Id == 1).ToArray();
            int existingSpawns = 0;
            foreach (var point in map.PointObjects)
            {
                if (point.Type == 3) existingSpawns++;
                if (point.X < 0 || point.Y < 0 || point.X > maxX || point.Y > maxY) continue;
                int x = point.X / collision.BppX, y = point.Y / collision.BppY;
                if (x < columns && y < rows) occupied.Add(y * collision.X + x);
            }
            AvailableCells = Candidates().Count();
            MaximumCount = Math.Min(AvailableCells, Math.Max(0, MonsterPointLimit - existingSpawns));
        }

        public PointObject[] Sample(int count, Random random)
        {
            if (count <= 0 || count > MaximumCount) throw new ArgumentOutOfRangeException(nameof(count));
            if (random == null) throw new ArgumentNullException(nameof(random));
            var points = new PointObject[count];
            int remaining = AvailableCells, written = 0;
            foreach (int cell in Candidates())
            {
                if (random.Next(remaining--) >= count - written) continue;

                var point = new PointObject
                {
                    Type = 3,
                    X = Center(cell % collision.X, collision.BppX, maxX),
                    Y = Center(cell / collision.X, collision.BppY, maxY)
                };
                // Scramble the selected records independently of their row-major scan order.
                int index = random.Next(written + 1);
                points[written++] = points[index];
                points[index] = point;
                if (written == count) break;
            }
            if (written != count) throw new InvalidOperationException("The collision layer changed during placement.");
            return points;
        }

        private IEnumerable<int> Candidates()
        {
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int cell = y * collision.X + x;
                    if (collision.Data[cell] == 0 && !occupied.Contains(cell) && !PortalBlocks(x, y)) yield return cell;
                }
        }

        private bool PortalBlocks(int column, int row)
        {
            if (portalRanges.Length == 0) return false;
            int worldX = Center(column, collision.BppX, maxX);
            int worldY = Center(row, collision.BppY, maxY);
            int x = worldX / NativeCollisionStep, y = worldY / NativeCollisionStep;
            foreach (var range in portalRanges)
                if ((x >= range.X1 / NativeCollisionStep && x < range.X2 / NativeCollisionStep &&
                     y >= range.Y1 / NativeCollisionStep && y < range.Y2 / NativeCollisionStep) ||
                    (worldX > range.X1 && worldX < range.X2 && worldY > range.Y1 && worldY < range.Y2))
                    return true;
            return false;
        }

        private static int Center(int cell, int step, int max)
        {
            int start = cell * step;
            return start + (int)(Math.Min((long)step, (long)max - start + 1) / 2);
        }
    }
}
