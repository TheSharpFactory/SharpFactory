#region Usings
using System.Collections.Generic;
using System.Text.Json.Serialization;
#endregion

namespace SF.Engine.Settings;

/// <summary>
/// The source-generated System.Text.Json metadata for the settings file: no reflection at run time.
/// </summary>
//no DefaultIgnoreCondition: every value is written, so CheckForUpdates = false survives a round trip
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(SyncTarget))]
[JsonSerializable(typeof(List<SyncTarget>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, double>))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext
{
}
