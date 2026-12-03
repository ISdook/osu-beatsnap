using System;
using System.IO;
using System.Text;
using OsuBeatsnap.Core.Beatmaps;

namespace OsuBeatsnap.Core.Tests;

/// <summary>Beatmap fixtures built from text so every number in the assertions is visible in the test.</summary>
internal static class TestMaps
{
    public static string Standard(int mode = 0, string version = "Insane", int beatmapId = 123, string tags = "tag1 tag2") => @"osu file format v14

[General]
AudioFilename: audio.mp3
AudioLeadIn: 0
PreviewTime: 10000
Countdown: 0
SampleSet: Soft
StackLeniency: 0.7
Mode: " + mode + @"
LetterboxInBreaks: 0
WidescreenStoryboard: 1
CustomUnknownKey: keep me

[Editor]
Bookmarks: 1000,2000
DistanceSpacing: 1.1
BeatDivisor: 4
GridSize: 4
TimelineZoom: 1

[Metadata]
Title:Test Song: Remix?
TitleUnicode:テスト
Artist:Some Artist
ArtistUnicode:アーティスト
Creator:Mapper
Version:" + version + @"
Source:
Tags:" + tags + @"
BeatmapID:" + beatmapId + @"
BeatmapSetID:456

[Difficulty]
HPDrainRate:5
CircleSize:4
OverallDifficulty:8
ApproachRate:9
SliderMultiplier:1.4
SliderTickRate:1

[Events]
//Background and Video events
0,0,""bg, name.jpg"",0,0
Video,500,""video.avi"",0,0
//Break Periods
2,20000,25000
//Storyboard Layer 0 (Background)
Sprite,Background,Centre,""sb.png"",320,240
 F,0,1000,,1

[TimingPoints]
1000,500,4,2,0,60,1,0
5000,-50,4,2,0,60,0,0
10000,400,4,2,0,60,1,1

[Colours]
Combo1 : 255,0,0
SliderTrackOverride : 1,2,3
SliderBorder : 4,5,6

[HitObjects]
256,192,1000,5,0,0:0:0:0:
100,100,2000,2,0,L|200:100,1,100,0|0,0:0|0:0,0:0:0:0:
256,192,3000,12,0,6000,0:0:0:0:
300,300,20001,1,0,0:0:0:0:
64,128,30001,1,0,0:0:0:0:
";

    public static string Mania => @"osu file format v14

[General]
AudioFilename: audio.mp3
PreviewTime: 5000
Mode: 3

[Metadata]
Title:Mania
Artist:A
Creator:C
Version:4K
BeatmapID:9
BeatmapSetID:9

[Difficulty]
HPDrainRate:7
CircleSize:4
OverallDifficulty:7
ApproachRate:5
SliderMultiplier:1.4
SliderTickRate:1

[Events]
0,0,""bg.png"",0,0

[TimingPoints]
0,300,4,1,0,100,1,0

[HitObjects]
64,192,1000,1,0,0:0:0:0:
192,192,2000,128,0,3500:0:0:0:0:
320,192,4000,1,0,0:0:0:0:
";

    /// <summary>Legacy v5 file: 6-field timing points, no ApproachRate, no [Colours].</summary>
    public static string LegacyV5 => @"osu file format v5

[General]
AudioFilename: old.mp3
PreviewTime: -1
Mode: 0

[Metadata]
Title:Old
Artist:Oldie
Creator:Me
Version:Easy

[Difficulty]
HPDrainRate:3
CircleSize:3
OverallDifficulty:6
SliderMultiplier:1.2
SliderTickRate:2

[TimingPoints]
0,600,4,1,0,70
3000,-100,4,1,0,70

[HitObjects]
100,100,500,1,0
200,200,1500,1,0
";

    public static string EmptyMap => @"osu file format v14

[General]
AudioFilename: audio.mp3

[Metadata]
Title:Empty
Artist:A
Creator:C
Version:None

[Difficulty]
HPDrainRate:5
CircleSize:5
OverallDifficulty:5
ApproachRate:5

[TimingPoints]
0,500,4,1,0,100,1,0

[HitObjects]
";

    public static BeatmapDocument Parse(string text, string filename = "") => new OsuBeatmapParser().ParseText(text, filename);

    public static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "osubeatsnap-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string WriteMap(string dir, string name, string content)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }
}
