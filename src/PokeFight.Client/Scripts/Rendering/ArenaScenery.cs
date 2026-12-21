using Godot;
using System;
using System.Collections.Generic;
using PokeFight.Core.Combat.Movement;

namespace PokeFight.Client;

// Decorative pixels are batched. Only the boxes read from ArenaMaps have gameplay collision.
internal sealed class ArenaScenery
{
    private readonly List<(Transform3D Transform, Color Tint)> _blocks = [];
    private readonly Random _random = new(281);
    private float Rand(float a, float b) => Mathf.Lerp(a, b, _random.NextSingle());
    public void Populate(Node3D root, ArenaId map)
    {
        switch (map)
        {
            case ArenaId.League: League(); break;
            case ArenaId.Creek: Creek(root); break;
            case ArenaId.Caldera: Caldera(); break;
            case ArenaId.Glacier: Glacier(); break;
            case ArenaId.Ruins: Ruins(); break;
            case ArenaId.Harbor: Harbor(); break;
        }
        foreach (var b in ArenaMaps.Get(map).Obstacles) Cover(b, map);
        Flush(root, true);
    }
    private void Flush(Node3D root, bool solid)
    {
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .94f } },
            InstanceCount = _blocks.Count
        };
        for (int i = 0; i < _blocks.Count; i++)
        {
            mesh.SetInstanceTransform(i, _blocks[i].Transform);
            mesh.SetInstanceColor(i, _blocks[i].Tint.SrgbToLinear());
        }
        root.AddChild(new MultiMeshInstance3D
        {
            Multimesh = mesh,
            Layers = solid ? 3u : 1u,
            CastShadow = solid ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        });
        _blocks.Clear();
    }

    private void Cover(Obstacle b, ArenaId map)
    {
        float x = (b.MinX + b.MaxX) * .0005f, z = (b.MinZ + b.MaxZ) * .0005f;
        float w = (b.MaxX - b.MinX) * .001f, d = (b.MaxZ - b.MinZ) * .001f, h = b.Height * .001f;
        if (map == ArenaId.Creek && w < 1.4f)
        {
            Block(x, h * .46f, z, w * .84f, h * .92f, d, "794532");
            Block(x, h * .46f, z, w, h * .93f, d * .78f, "a45b31");
            for (int i = -1; i <= 1; i++) Block(x + i * .31f, h * .32f, z + .48f, .16f, h * .58f, .19f, "673935");
            Block(x, h - .045f, z, w * .86f, .09f, d * .84f, "f9bd65");
            Block(x, h + .005f, z, w * .56f, .018f, d * .53f, "be773e");
            Block(x, h + .015f, z, w * .31f, .011f, d * .28f, "ffd480");
        }
        else if (map == ArenaId.Ruins)
        {
            Block(x, h * .5f, z, w, h, d, "975032");
            bool alongX = w > d;
            for (int j = 0; j < 3; j++) for (int i = -1; i <= 1; i++)
            {
                float offset = i * .333f;
                Block(x + (alongX ? offset * w : 0), h * (j + .5f) / 3, z + (alongX ? 0 : offset * d),
                    alongX ? w * .33f : w + .04f, h * .32f, alongX ? d + .04f : d * .33f,
                    j == 2 ? "ffda88" : (j + i) % 2 == 0 ? "d48a4c" : "eda55e");
            }
            Block(x, h * .67f, z, w + .06f, .07f, d + .06f, "198d93");
            for (int j = -1; j <= 1; j++)
            {
                float px = x + (alongX ? j * .65f : 0), pz = z + (alongX ? 0 : j * .65f);
                Block(px, h + .008f, pz, .41f, .02f, .41f, "226064", .785f);
                Block(px, h + .022f, pz, .235f, .02f, .235f, "ffcc61", .785f);
            }
        }
        else
        {
            bool rock = map == ArenaId.Creek;
            Block(x, h * .4f, z, w, h * .8f, d, rock ? "64717a" : "38283e");
            Block(x, h * .72f, z, w + .016f, .09f, d + .016f, rock ? "749884" : "cb4531");
            Block(x, h * .89f, z, w * .94f, h * .22f, d * .95f, rock ? "99af84" : "685165");
            for (int i = 0; i < 6; i++) Block(x + Rand(-.36f, .36f) * w, h, z + Rand(-.37f, .37f) * d, .16f, .015f, .09f, rock ? "bad25b" : "917078");
        }
    }

    private void League()
    {
        string[] crowd = ["39ccd8", "ff694c", "ffce6b", "5990ec", "705fc8", "f2faff"];
        for (int side = 0; side < 4; side++)
        {
            float angle = side * Mathf.Pi / 2;
            void Rail(float x, float y, float r, float w, float h, float d, string color)
            {
                var p = new Vector3(x, y, -r).Rotated(Vector3.Up, angle);
                Block(p.X, p.Y, p.Z, w, h, d, color, angle);
            }
            Rail(0, .31f, 10.18f, 20.6f, .62f, .34f, "192c59");
            for (int i = -9; i <= 9; i++) Rail(i, .48f, 10, .87f, .13f, .04f, i < 0 ? "53fcee" : "ff755e");
            for (int j = 0; j < 5; j++)
            {
                float y = .56f + j * (side == 2 ? .08f : .51f), r = 10.9f + j * .87f;
                Rail(0, y * .5f, r, 2 * r, y, .91f, j % 2 == 0 ? "283c6c" : "354876");
                for (int i = -17; i <= 17; i++) if (i % 6 != 0)
                {
                    float x = i * .59f;
                    Rail(x, y + .2f, r, .42f, .43f, .3f, crowd[_random.Next(crowd.Length)]);
                    Rail(x, y + .52f, r, .29f, .27f, .26f, _random.Next(2) == 0 ? "e7ae88" : "74435c");
                    Rail(x + .2f, y + Rand(.38f, .75f), r, .074f, .34f, .07f, x < 0 ? "55ffea" : "ff7574");
                }
            }
        }
    }

    private void Caldera()
    {
        for (int i = 0; i < 365; i++)
        {
            float x = Rand(-19, 19), z = Rand(-18, 17);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < 10.55f) continue;
            float h = Rand(.5f, z > 9 ? 1.3f : 5), w = Rand(.85f, 2.6f);
            Block(x, h * .5f, z, w, h, w, "251c34", .22f);
            Block(x, h * .89f, z, w + .035f, .13f, w + .04f, "e65434", .22f);
            Block(x, h, z, w, .15f, w, "5e4254", .22f);
        }
        foreach (int sign in new[] { -1, 1 }) for (int i = 0; i < 8; i++)
        {
            float x = sign * (6.85f + i * .44f), z = -10.6f;
            Block(x, 2.9f, z, .5f, 5.8f, 1, "422039");
            Block(x, 2.5f, z + .55f, .39f, 5, .13f, i % 3 == 0 ? "ffba3b" : "ff5726");
        }
    }

    private void Glacier()
    {
        for (int i = 0; i < 180; i++)
        {
            float x = Rand(-19, 19), z = Rand(-18, 15);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < 10.65f) continue;
            float h = Rand(.42f, z > 9 ? 1.15f : 4.9f), w = Rand(.6f, 2.3f);
            float tilt = Rand(-.45f, .45f);
            Block(x, h * .5f, z, w, h, w, "5787bf", tilt);
            Block(x, h * .8f, z, w + .03f, h * .37f, w + .03f, "92e5ff", tilt);
            Block(x, h, z, w + .09f, .19f, w + .09f, "efffff", tilt);
        }
        for (int i = 0; i < 18; i++)
        {
            float x = Rand(-13, 13), z = Rand(-16, -10.9f);
            for (int j = 0; j < 5; j++)
            {
                float w = 2.1f - j * .36f;
                Block(x, .9f + j * .65f, z, w, .9f, w, "22647e", .64f);
                Block(x, 1.29f + j * .65f, z, w + .08f, .3f, w + .08f, "d7f4ff", .64f);
            }
        }
    }

    private void Ruins()
    {
        // Wind-scoured fragments, inset mosaic and small tufts around the arena.
        for (int i = 0; i < 175; i++)
        {
            float x = Rand(-10, 10), z = Rand(-10, 10);
            if (x * x + z * z < 36) continue;
            float w = Rand(.09f, .6f);
            Block(x, .029f, z, w, .09f, w * .71f, i % 2 == 0 ? "d59156" : "ffcb76", .18f);
            if (i % 4 != 0) continue;
            for (int j = -2; j <= 2; j++) Block(x + j * .09f, .069f, z + Rand(-.09f, .09f), .064f, Rand(.16f, .45f), .065f, j % 2 == 0 ? "50835c" : "94ae57");
        }
        for (int i = 0; i < 14; i++) Block(6.2f, .25f + i * .48f, -18, 13 - i * .86f, .53f, 13 - i * .86f, i % 3 == 1 ? "d39756" : "fbc77a");
        for (int i = -4; i <= 4; i++)
        {
            float x = i * 3.05f, z = -10.7f, h = i % 3 == 0 ? 1.55f : 3.55f;
            Block(x, h * .5f, z, .89f, h, .9f, "d68e51");
            for (int j = 0; j < 4; j++) Block(x, h * j * .26f + .13f, z, 1.07f, .18f, 1.03f, j == 3 ? "27888c" : "ffcd73");
            Block(x, h, z, 1.35f, .46f, 1.32f, "ffe2a4");
            if (i % 3 == 1 || i % 3 == -2) Block(x + 1.52f, h + .44f, z, 4.42f, .53f, 1.11f, "c6784b");
        }
        for (int i = 0; i < 160; i++)
        {
            float x = Rand(-16, 16), z = Rand(-12, 14);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < 10.6f) continue;
            float w = Rand(1, 4);
            Block(x, .24f, z, w, .51f, w, "ffbf66", .16f);
            Block(x, .51f, z, w * .69f, .23f, w * .63f, "ffd68d", .16f);
            if (i % 4 != 0) continue;
            Block(x, 1, z, .28f, 1.8f, .3f, "2e9877");
            Block(x + .27f, 1.17f, z, .56f, .19f, .24f, "319d72");
            Block(x + .49f, 1.36f, z, .17f, .52f, .24f, "59b868");
            Block(x, 1.97f, z, .2f, .18f, .2f, "fa5341");
        }
    }

    private void Harbor()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 35; i++)
            {
                float x = side * (8.45f + Rand(.1f, 1.6f)), z = Rand(-8, 8);
                Block(x, .025f, z, Rand(.15f, .53f), .045f, .083f, "e6ffff");
            }
            foreach (float x in new[] { -8.2f, -6, -4, 4, 6, 8.2f })
            {
                float z = side * 6.29f;
                Block(x, .17f, z, .31f, .57f, .32f, "613138");
                Block(x, .34f, z, .33f, .09f, .34f, "fff7cf");
                Block(x, .51f, z, .34f, .14f, .35f, "ed6543");
                if (Mathf.Abs(x) == 6) for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.Tau / 16;
                    Block(x + Mathf.Cos(a) * .49f, .12f, z + side * 1.33f + Mathf.Sin(a) * .49f, .27f, .23f, .24f, i % 4 < 2 ? "ff5630" : "fff4d3", -a);
                }
            }
        }
        for (int i = -10; i <= 10; i += 2) foreach (int sign in new[] { -1, 1 })
        {
            Block(i, .18f, 10.12f * sign, .29f, .61f, .29f, "784736");
            Block(i, .51f, 10.12f * sign, .37f, .11f, .37f, "ffc879");
            Block(sign * 10.12f, .15f, i, .35f, .48f, .35f, "844330");
            Block(sign * 10.12f, .46f, i, .38f, .16f, .38f, "ffe3a6");
        }
        for (int i = 0; i < 6; i++)
        {
            float x = -11 + i * 4.5f, z = -12 - (i % 3) * 1.4f;
            Block(x, .18f, z, 2.35f, .43f, .85f, "923c38");
            Block(x, .46f, z, 2.6f, .17f, .94f, "fbca53");
            Block(x, 1.82f, z, .08f, 2.64f, .09f, "763949");
            for (int j = 0; j < 9; j++)
            {
                float w = 1.21f - j * .13f;
                Block(x + w * .5f, .88f + j * .25f, z, w, .25f, .07f, j % 4 == 2 ? "ff6650" : "fff3d2");
                Block(x - w * .4f, .89f + j * .19f, z, w * .72f, .19f, .06f, "64c4da");
            }
        }
        for (int i = 0; i < 8; i++) Block(-12, .37f + i * .7f, -7, 2.2f - i * .13f, .73f, 2.2f - i * .13f, i % 2 == 0 ? "fff9dc" : "ed4547");
        Block(-12, 5.88f, -7, 1.38f, .64f, 1.35f, "ffe27b");
        Block(-12, 6.35f, -7, 1.76f, .33f, 1.74f, "243e6b");
    }

    private void Block(float x, float y, float z, float w, float h, float d, string color, float angle = 0) =>
        _blocks.Add((new(new Basis(Vector3.Up, angle) * Basis.FromScale(new(w, h, d)), new(x, y, z)), new(color)));

    private void Tree(float x, float z, float size)
    {
        Block(x, size * .3f, z, .34f * size, size, .35f * size, "734531");
        string[] palette = _random.Next(4) switch
        {
            0 => ["884342", "c45b37", "ee8642", "ffc356"],
            1 => ["174946", "1c7351", "43a45a", "8fc94a"],
            _ => ["173c41", "166057", "288365", "53ad58"]
        };
        for (int j = 0; j < 4; j++)
        {
            float span = size * (1.65f - .32f * j);
            float y = size * (.89f + j * .44f);
            Block(x, y, z, span, .58f * size, span * .62f, palette[j]);
            Block(x, y, z, span * .62f, .6f * size, span, palette[j]);
        }
    }

    private void Creek(Node3D root)
    {
        for (int i = 0; i < 185; i++)
        {
            float x = Rand(-23, 23), z = Rand(-24, 20);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) > 11.2f) Tree(x, z, z > 10 && Mathf.Abs(x) < 12 ? .62f : Rand(.85f, 2.25f));
        }
        for (int side = -1; side <= 1; side += 2)
            for (int i = -9; i <= 9; i += 2)
            {
                Block(i, .43f, side * 10.3f, .18f, .95f, .18f, "956141");
                Block(side * 10.3f, .43f, i, .18f, .95f, .18f, "956141");
                Block(i + 1, .59f, side * 10.3f, 2, .16f, .12f, "bd8645");
                Block(side * 10.3f, .59f, i + 1, .12f, .16f, 2, "bd8645");
            }
        for (int i = 0; i < 120; i++)
        {
            float x = Rand(-18, 18), z = -5.35f - 1.2f * Mathf.Sin(x * .42f) - .38f * Mathf.Sin(x * .95f);
            if (Mathf.Abs(x + 3.6f) < 1.35f) continue;
            z += Rand(1.08f, 1.48f) * (i % 2 == 0 ? -1 : 1);
            float s = Rand(.08f, .38f);
            Block(x, .045f, z, s * 1.5f, s * .68f, s, i % 3 == 0 ? "aaa997" : "708385", Rand(0, 1));
        }
        for (int i = 0; i < 13; i++)
            Block(-3.6f, .085f, -6.05f + i * .30f, 2.2f, .135f, .275f, i % 2 == 0 ? "bc7d42" : "d69c51");
        foreach (float x in new[] { -4.58f, -2.62f })
        {
            Block(x, .27f, -4.25f, .11f, .13f, 4.05f, "764433");
            foreach (float z in new[] { -6.05f, -2.45f })
            {
                Block(x, .39f, z, .24f, .8f, .24f, "784539");
                Block(x, .89f, z, .31f, .31f, .31f, "ffe992");
                Block(x, 1.1f, z, .42f, .12f, .42f, "414454");
            }
        }
        Flush(root, true);
        string[] colors = ["fff9cd", "ffb52d", "fff9e1", "ff7886", "cd9cff"];
        for (int i = 0; i < 1050; i++)
        {
            float x = Rand(-15, 15), z = Rand(-13, 14);
            if (Mathf.Abs(z + 5.35f + 1.2f * Mathf.Sin(x * .42f) + .38f * Mathf.Sin(x * .95f)) < 1.4f) continue;
            bool inside = x * x + z * z < 26;
            if (inside && i % 5 != 0) continue;
            float h = inside ? .07f : Rand(.10f, .24f);
            Block(x, h * .5f, z, .055f, h, .065f, "49823d");
            Block(x + .075f, h * .33f, z, .084f, h * .65f, .065f, "94c84e");
            if (i % 3 == 0 && !inside) Block(x, h, z, .115f, .09f, .12f, colors[i % 5]);
        }
        Flush(root, false);
    }

}
