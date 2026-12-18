using Godot;
using System;

namespace PokeFight.Client;

// Original local silhouettes, facing right. Colors follow the primary type.
internal static class PixelArt
{
    private static readonly string[] Plume = [
        "       ##              ##",
        "      #hh#            #hh#",
        "      #whh##        ##haw#",
        "      #waahh########haad#",
        "      #wadahhhhhhhhaada#",
        "     ##aaddaaaaaaaaddaa##",
        "    #haaaaddaaawaaaddaaah#",
        "    #haaaaaaaawhwaaaaaaah#",
        "   #haaa#####aahaa#####aa#",
        "   #haa#wwww##aaa##wwww#aa#",
        "   #aa#wwe#ww#ddd#wwe#ww#a#",
        "   #aa#wweeew#dyd#wweeew#a#",
        "   #daa#wwww#dyyyd#www#aa#",
        " ## #daaa##ddddydddd##aaa#",
        "#ah###ddaaawwwwwwwwwaaad#",
        "#aahha#ddawwwhwwwhwwwad#",
        " #daaah##awwwwhwhwwwww#",
        "  #ddaahha#wwwawawwwwa#",
        " ##ddaaaaah#wwwwwwwwa#",
        "#aaahhadddd#ahwwwwwa#",
        " ##aaaaddd##daaaaad#",
        "   #########ddddd##",
        "         #yy###yy#",
        "        #yyy##yyy#",
        "        ####  ####"
    ];
    private static readonly string[] Ember = [
        "             ##     ##",
        "            #wh#   #wh#",
        "     ##    #wyh####wyh#",
        "    #hh#  ##yhhhaaayhh##",
        "   #hyha##hhhyyyyyhhhaaa#",
        "   #yaaahhhyyaaahhhhhhaaa#",
        "  ##aaahhyyaaaahhhaaaaaaa#",
        " #hhahhyyaaaadahhaddddddaa#",
        "#hyhhyaaaaadddhaaawww###aa#",
        "#haaahaaaadddddaaawwwe#wa#",
        " #aaahhaaddhhdddaawwweeewa##",
        " #dahhaaddhyyhddaaawwwwahhh#",
        " #dhaaaaddhyhdddaaaaahhha#ah#",
        "#hhaaaddddhaddddaaahhhhaaaa#",
        "#yaaadddddddddddwwwaaaaaaw#",
        "#haaaddddaaadddaawwwwwwww#",
        " #ddaaddahhaadddddhhhhhha#",
        "  #dddadhhhhaadddddaaadd#",
        "   ###ddaaahadddddadahaa#",
        "    #aadddad#######aaadd#",
        "    #aaaddd#    #aaaadd#",
        "    #ywywd#     #ywywd#",
        "     #####       #####"
    ];

    public static SpriteClip Create(string type)
    {
        var hue = type switch
        {
            "Dark" => .718f,
            "Fire" => .035f,
            "Water" => .59f,
            "Grass" => .3f,
            "Electric" => .13f,
            _ => (Array.IndexOf(new[] { "Flying", "Ground", "Steel", "Poison", "Fighting", "Dragon", "Ghost",
                "Ice", "Psychic", "Rock", "Fairy", "Normal", "Bug" }, type) + 1) / 14f
        };
        Color[] colors = [new("191631"), Color.FromHsv(hue, .68f, .46f), Color.FromHsv(hue, .72f, .88f),
            Color.FromHsv(hue + .028f, .45f, 1), new("fff6d6"), new("ffcf53"), new("31e9ed")];
        var art = type == "Fire" ? Ember : Plume;
        using var image = Image.CreateEmpty(32, 28, false, Image.Format.Rgba8);
        for (int y = 0; y < art.Length; y++)
            for (int x = 0; x < art[y].Length; x++)
            {
                int i = "#dahwye".IndexOf(art[y][x]);
                if (i >= 0) image.SetPixel(x + 1, 28 - art.Length + y, colors[i]);
            }
        return new([ImageTexture.CreateFromImage(image)], 1, false);
    }
}
