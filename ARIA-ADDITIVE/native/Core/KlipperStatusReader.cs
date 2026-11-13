using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aria.Additive.Core;

internal sealed record KlipperStatusFacts(string? PrimaryMcuVersion,string? ActiveExtruder,double? ConfiguredNozzleMm);
internal static partial class KlipperStatusReader
{
    internal static KlipperStatusFacts? Parse(JsonElement root)
    {
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("result",out var result)||result.ValueKind!=JsonValueKind.Object||
            !result.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.Object)return null;
        var mcu=Object(status,"mcu");string? version=null;
        if(mcu is {} m&&m.TryGetProperty("mcu_version",out var v)&&v.ValueKind!=JsonValueKind.Null)
            version=PrinterJsonReader.Version(m,"mcu_version")??throw new JsonException();
        string? extruder=null;var toolhead=Object(status,"toolhead");
        if(toolhead is {} t&&t.TryGetProperty("extruder",out var e)&&e.ValueKind!=JsonValueKind.Null){
            if(e.ValueKind!=JsonValueKind.String)throw new JsonException();var text=e.GetString();
            if(text is not null&&text.Length<=12&&Extruder().IsMatch(text))extruder=text;
        }
        double? nozzle=null;var config=Object(status,"configfile");var settings=config is {} c?Object(c,"settings"):null;
        var active=settings is {} s&&extruder is not null?Object(s,extruder):null;
        if(active is {} a&&a.TryGetProperty("nozzle_diameter",out var n)&&n.ValueKind!=JsonValueKind.Null){
            if(n.ValueKind!=JsonValueKind.Number||!n.TryGetDouble(out var number)||!double.IsFinite(number)||number is <=0 or >10)throw new JsonException();nozzle=number;
        }
        return new(version,extruder,nozzle);
    }
    private static JsonElement? Object(JsonElement parent,string key){
        if(!parent.TryGetProperty(key,out var value)||value.ValueKind==JsonValueKind.Null)return null;
        if(value.ValueKind!=JsonValueKind.Object)throw new JsonException();return value;
    }
    [GeneratedRegex("\\Aextruder([1-9][0-9]{0,2})?\\z",RegexOptions.CultureInvariant)]private static partial Regex Extruder();
}
