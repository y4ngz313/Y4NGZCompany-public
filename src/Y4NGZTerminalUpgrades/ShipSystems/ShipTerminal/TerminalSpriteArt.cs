using UnityEngine;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class TerminalSpriteArt
    {
        internal static Texture2D BuildLucky8Texture()
        {
            const int textureSize = 16;
            var texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false)
            {
                name = "LGU_TerminalLucky8SpriteAtlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color fill = Color.white;
            string[] rows =
            {
                "................",
                ".....######.....",
                "...###....###...",
                "..###......###..",
                "..###......###..",
                "...###....###...",
                ".....######.....",
                "....########....",
                "...###....###...",
                "..###......###..",
                "..###......###..",
                "...###....###...",
                ".....######.....",
                "................",
                "................",
                "................",
            };

            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                    texture.SetPixel(x, y, rows[y][x] == '#' ? fill : clear);
            }
            texture.Apply(false, false);
            return texture;
        }

        internal static Texture2D BuildOilRigTexture()
        {
            const int textureSize = 16;

            var texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false)
            {
                name = "LGU_TerminalOilRigSpriteAtlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                    texture.SetPixel(x, y, clear);
            }

            Color fill = Color.white;
            string[] rows =
            {
                "................",
                "................",
                "......####......",
                "...##########...",
                "..############..",
                ".#####....#####.",
                ".#####....#####.",
                "..###......###..",
                "..###......###..",
                ".#####....#####.",
                ".#####....#####.",
                "..############..",
                "...##########...",
                "......####......",
                "................",
                "................",
            };

            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                {
                    if (rows[y][x] == '#')
                        texture.SetPixel(x, y, fill);
                }
            }

            texture.Apply(false, false);
            return texture;
        }

        internal static Texture2D BuildFuelTexture()
        {
            const int textureSize = 16;

            var texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false)
            {
                name = "LGU_TerminalFuelSpriteAtlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                    texture.SetPixel(x, y, clear);
            }

            Color fill = Color.white;
            string[] rows =
            {
                "................",
                "................",
                ".......##.......",
                "......####......",
                ".....######.....",
                "....########....",
                "...##########...",
                "...##########...",
                "..############..",
                "..############..",
                "..############..",
                "...##########...",
                "....########....",
                ".....######.....",
                "................",
                "................",
            };

            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                {
                    if (rows[y][x] == '#')
                        texture.SetPixel(x, y, fill);
                }
            }
            texture.Apply(false, false);
            return texture;
        }
    }
}
