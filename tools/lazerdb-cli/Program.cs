using System;
using System.IO;
using System.Text.Json;
using OsuBeatsnap.LazerDb;

// usage: lazerdb-cli <request.json>   → prints the result as JSON; exit 2 = refused (LazerDatabaseException), 1 = crash
try
{
    var request = JsonSerializer.Deserialize<LazerDifficultyRequest>(File.ReadAllText(args[0]))!;
    var result = LazerDatabase.AddDifficulty(request);
    Console.WriteLine(JsonSerializer.Serialize(result));
    return 0;
}
catch (LazerDatabaseException ex)
{
    Console.Error.WriteLine("REFUSED: " + ex.Message);
    return 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine("CRASH: " + ex);
    return 1;
}
