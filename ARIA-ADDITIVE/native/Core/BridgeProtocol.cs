using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class PolicyException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed record BridgeRequest(int Version, Guid RequestId, string Command, JsonElement Payload);
public sealed record RunCommand(RunRequest Request, string Scenario);
public sealed record CancelCommand(Guid RunId);
public sealed record RevisionCommand(int Revision);
public sealed record ExportCommand(JsonElement Report);
public sealed record BridgeError(string Code, string Message);
public sealed record BridgeReply(int Version, Guid RequestId, string Kind, object? Payload, BridgeError? Error = null);

public static class BridgeProtocol
{
    public const string Origin = "https://aria-additive.invalid";
    public const int MaximumMessageBytes = 128 * 1024;
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 24
    };

    public static bool IsTrustedSource(string? source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.Host == "aria-additive.invalid" &&
        uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo);

    public static BridgeRequest Parse(string source, string json)
    {
        if (!IsTrustedSource(source)) throw new PolicyException("ORIGIN_DENIED", "Источник сообщения запрещён.");
        if (Encoding.UTF8.GetByteCount(json) > MaximumMessageBytes) throw new PolicyException("PAYLOAD_LIMIT", "Сообщение слишком большое.");
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
            RejectDuplicateProperties(document.RootElement);
            var request = document.RootElement.Deserialize<BridgeRequest>(Json)
                ?? throw new JsonException();
            if (request.Version != 1 || request.RequestId == Guid.Empty || request.Payload.ValueKind != JsonValueKind.Object)
                throw new JsonException();
            if (request.Command is not ("session.info" or "catalog.list" or "reference.status" or "model.pick" or "model.demo" or "model.placement" or "model.rotate" or "run.start" or "run.cancel" or "run.invalidate" or "artifact.save" or "report.save" or "discovery.configure" or "discovery.state" or "discovery.scan" or "discovery.cancel" or "equipment.passport" or "equipment.review" or "equipment.inspect" or "equipment.inspect.cancel" or "mdns.state" or "mdns.configure" or "mdns.browse" or "mdns.cancel" or "mdns.adopt"))
                throw new PolicyException("COMMAND_DENIED", "Операция не разрешена.");
            return request;
        }
        catch (JsonException) { throw new PolicyException("INVALID_MESSAGE", "Неверный формат сообщения."); }
    }

    public static T Payload<T>(BridgeRequest request)
    {
        try { return request.Payload.Deserialize<T>(Json) ?? throw new JsonException(); }
        catch (JsonException) { throw new PolicyException("INVALID_PAYLOAD", "Неверные параметры операции."); }
    }

    public static void RequireEmptyPayload(BridgeRequest request)
    {
        if (request.Payload.EnumerateObject().Any()) throw new PolicyException("INVALID_PAYLOAD", "Операция не принимает параметры.");
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException();
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }
}
