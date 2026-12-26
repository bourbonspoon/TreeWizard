using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace TreeWizard.App
{
    /// <summary>Preview the root weights on an incline. The generated mesh stays in design space.</summary>
    sealed class StudioSlope
    {
        readonly MeshFilter _filter;
        readonly Transform _ground;
        readonly SliderInt _degrees;
        readonly List<Vector3> _points = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Vector4> _tangents = new List<Vector4>();
        readonly List<Vector2> _weights = new List<Vector2>();
        Mesh _display;
        Mesh _source;
        int _angle;
        public float Rise { get; private set; }

        public StudioSlope(MeshFilter filter, Transform ground, SliderInt degrees)
        {
            _filter = filter;
            _ground = ground;
            _degrees = degrees;
        }

        // Rebuild() repopulates the same source mesh and rebinds the filter.
        // Take a fresh copy on that signal, even if the vertex count is unchanged.
        public void Refresh(Mesh source)
        {
            if (source == null || _ground == null) return;
            bool available = source.HasVertexAttribute(VertexAttribute.TexCoord3);
            if (_degrees.enabledSelf != available) _degrees.SetEnabled(available);
            if (!available) _degrees.SetValueWithoutNotify(0);
            int angle = Mathf.Clamp(_degrees.value, _degrees.lowValue, _degrees.highValue);
            bool rebuilt = _display != null && _filter.sharedMesh != _display;
            if (_angle == angle && !rebuilt) return;
            if (rebuilt || angle == 0) Reset();
            if (angle == 0) return;

            if (_display == null)
            {
                _source = source;
                _display = Object.Instantiate(source);
                _display.hideFlags = HideFlags.DontSave;
                _filter.sharedMesh = _display;
                _source.GetUVs(3, _weights);
            }
            _angle = angle;
            _ground.localRotation = Quaternion.Euler(0, 0, angle);
            Rise = Mathf.Tan(angle * Mathf.Deg2Rad);
            _source.GetVertices(_points);
            _source.GetNormals(_normals);
            _source.GetTangents(_tangents);
            for (int i = 0; i < _weights.Count; i++)
            {
                if (_weights[i].x <= 0) continue;
                float slope = Rise * _weights[i].x;
                var p = _points[i];
                var n = _normals[i];
                var t = _tangents[i];
                p.y += p.x * slope;
                n.x -= n.y * slope;
                t.y += t.x * slope;
                _points[i] = p;
                _normals[i] = n.normalized;
                var tangent = new Vector3(t.x, t.y, t.z).normalized;
                _tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, t.w);
            }
            _display.SetVertices(_points);
            _display.SetNormals(_normals);
            _display.SetTangents(_tangents);
            _display.RecalculateBounds();
        }

        public void Reset()
        {
            if (_filter != null && _display != null && _filter.sharedMesh == _display)
                _filter.sharedMesh = _source;
            if (_display != null) Object.Destroy(_display);
            _display = _source = null;
            if (_ground != null) _ground.localRotation = Quaternion.identity;
            Rise = _angle = 0;
        }
    }
}
