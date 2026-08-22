using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Saves every texture binding and transform touched by the monitor helper,
    /// then restores it byte-for-byte after an external takeover.
    /// </summary>
    internal sealed class MonitorMaterialBinding
    {
        internal static readonly string[] TextureProperties =
        {
            "_MainTex",
            "_BaseColorMap",
            "_BaseMap",
            "_UnlitColorMap",
            "_EmissiveColorMap",
            "_EmissionMap"
        };

        private static readonly string[] ColorProperties =
        {
            "_BaseColor",
            "_Color",
            "_EmissiveColor",
            "_EmissiveColorLDR"
        };

        private readonly List<TextureState> _textures = new List<TextureState>();
        private readonly List<ColorState> _colors = new List<ColorState>();
        private Texture _mainTexture;
        private Vector2 _mainScale;
        private Vector2 _mainOffset;
        private bool _emissionKeyword;
        private bool _emissiveMapKeyword;
        private bool _captured;

        internal MonitorMaterialBinding(Material material)
        {
            Material = material;
        }

        internal Material Material { get; }

        internal void Capture()
        {
            _textures.Clear();
            _colors.Clear();
            _captured = false;
            if (Material == null)
                return;

            try
            {
                _mainTexture = Material.mainTexture;
                _mainScale = Material.mainTextureScale;
                _mainOffset = Material.mainTextureOffset;
            }
            catch
            {
                _mainTexture = null;
                _mainScale = Vector2.one;
                _mainOffset = Vector2.zero;
            }

            for (int i = 0; i < TextureProperties.Length; i++)
            {
                string property = TextureProperties[i];
                try
                {
                    if (Material.HasProperty(property))
                    {
                        _textures.Add(new TextureState(
                            property,
                            Material.GetTexture(property),
                            Material.GetTextureScale(property),
                            Material.GetTextureOffset(property)));
                    }
                }
                catch { }
            }

            for (int i = 0; i < ColorProperties.Length; i++)
            {
                string property = ColorProperties[i];
                try
                {
                    if (Material.HasProperty(property))
                        _colors.Add(new ColorState(property, Material.GetColor(property)));
                }
                catch { }
            }

            _emissionKeyword = Material.IsKeywordEnabled("_EMISSION");
            _emissiveMapKeyword = Material.IsKeywordEnabled("_EMISSIVE_COLOR_MAP");
            _captured = true;
        }

        internal void Apply(Texture texture, Vector2 scale, Vector2 offset)
        {
            if (Material == null || texture == null)
                return;

            ShipPowerDisplay.ApplyTextureToMaterial(Material, texture);
            SetTextureTransform(Material, scale, offset);
        }

        internal void Restore()
        {
            if (!_captured || Material == null)
                return;

            try
            {
                Material.mainTexture = _mainTexture;
                Material.mainTextureScale = _mainScale;
                Material.mainTextureOffset = _mainOffset;
            }
            catch { }

            for (int i = 0; i < _textures.Count; i++)
            {
                TextureState state = _textures[i];
                try
                {
                    if (!Material.HasProperty(state.Property))
                        continue;
                    Material.SetTexture(state.Property, state.Texture);
                    Material.SetTextureScale(state.Property, state.Scale);
                    Material.SetTextureOffset(state.Property, state.Offset);
                }
                catch { }
            }

            for (int i = 0; i < _colors.Count; i++)
            {
                ColorState state = _colors[i];
                try
                {
                    if (Material.HasProperty(state.Property))
                        Material.SetColor(state.Property, state.Color);
                }
                catch { }
            }

            SetKeyword(Material, "_EMISSION", _emissionKeyword);
            SetKeyword(Material, "_EMISSIVE_COLOR_MAP", _emissiveMapKeyword);
            _captured = false;
        }

        internal static void SetTextureTransform(Material material, Vector2 scale, Vector2 offset)
        {
            if (material == null)
                return;

            try
            {
                material.mainTextureScale = scale;
                material.mainTextureOffset = offset;
            }
            catch { }

            for (int i = 0; i < TextureProperties.Length; i++)
            {
                string property = TextureProperties[i];
                try
                {
                    if (!material.HasProperty(property))
                        continue;
                    material.SetTextureScale(property, scale);
                    material.SetTextureOffset(property, offset);
                }
                catch { }
            }
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }

        private readonly struct TextureState
        {
            internal TextureState(string property, Texture texture, Vector2 scale, Vector2 offset)
            {
                Property = property;
                Texture = texture;
                Scale = scale;
                Offset = offset;
            }

            internal string Property { get; }
            internal Texture Texture { get; }
            internal Vector2 Scale { get; }
            internal Vector2 Offset { get; }
        }

        private readonly struct ColorState
        {
            internal ColorState(string property, Color color)
            {
                Property = property;
                Color = color;
            }

            internal string Property { get; }
            internal Color Color { get; }
        }
    }
}
