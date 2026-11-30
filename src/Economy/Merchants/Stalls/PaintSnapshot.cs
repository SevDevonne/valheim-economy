using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ValeriusEconomy
{
    internal sealed class PaintSnapshot
    {
        private const string Header = "#TerrainPaint:";
        private readonly Vector3 _center;
        private readonly float _yaw;
        private readonly float _spacing;
        private readonly Color?[][] _rows;

        private PaintSnapshot(Vector3 center, float yaw, float spacing, Color?[][] rows)
        {
            _center = center;
            _yaw = yaw;
            _spacing = spacing;
            _rows = rows;
        }

        /// <summary>
        /// Reads the optional Infinity Hammer paint grid without interpreting height or piece records.
        /// </summary>
        internal static PaintSnapshot Read(IEnumerable<string> lines)
        {
            string header = null;
            var rows = new List<Color?[]>();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (header != null)
                        break;
                    if (line.StartsWith(Header, StringComparison.OrdinalIgnoreCase))
                        header = line.Substring(Header.Length);
                    continue;
                }
                if (header == null || line.Length == 0)
                    continue;
                string[] fields = line.Split(';');
                if (rows.Count > 0 && fields.Length != rows[0].Length)
                    throw Errors.Format(Failure.InvalidPaintSnapshot);
                var row = new Color?[fields.Length];
                for (int x = 0; x < fields.Length; x++)
                {
                    if (string.IsNullOrWhiteSpace(fields[x]))
                        continue;
                    string[] channels = fields[x].Split(':');
                    if (channels.Length != 4)
                        throw Errors.Format(Failure.InvalidPaintSnapshot);
                    row[x] = new Color(Number(channels[0]), Number(channels[1]), Number(channels[2]), Number(channels[3]));
                }
                rows.Add(row);
            }
            if (header == null)
                return null;
            string[] parts = header.Split(';');
            if (parts.Length != 3 || rows.Count == 0)
                throw Errors.Format(Failure.InvalidPaintSnapshot);
            string[] center = parts[0].Split(',');
            if (center.Length != 3)
                throw Errors.Format(Failure.InvalidPaintSnapshot);
            float spacing = Number(parts[2]);
            if (spacing <= 0f)
                throw Errors.Format(Failure.InvalidPaintSnapshot);
            return new PaintSnapshot(new Vector3(Number(center[0]), Number(center[2]), Number(center[1])),
                Number(parts[1]), spacing, rows.ToArray());
        }

        private static float Number(string value)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                float.IsNaN(number) || float.IsInfinity(number))
                throw Errors.Format(Failure.InvalidPaintSnapshot);
            return number;
        }

        internal Vector3 Center(Transform root, Vector3 offset)
        {
            Quaternion capture = Quaternion.Euler(0f, _yaw, 0f);
            return root.position + Rotation(root) * (_center - capture * offset);
        }

        internal Quaternion Rotation(Transform root) => Quaternion.Euler(0f, root.eulerAngles.y - _yaw, 0f);

        internal Vector2 Extent => new Vector2(_rows[0].Length * _spacing / 2f, _rows.Length * _spacing / 2f);

        internal Color? Sample(Vector3 relative)
        {
            int x = Mathf.FloorToInt(relative.x / _spacing + _rows[0].Length / 2f);
            int z = Mathf.FloorToInt(relative.z / _spacing + _rows.Length / 2f);
            if (z < 0 || z >= _rows.Length || x < 0 || x >= _rows[0].Length)
                return null;
            return _rows[z][x];
        }
    }
}
