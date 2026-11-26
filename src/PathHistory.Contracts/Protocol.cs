using System.Text.Json;
using System.Text.Json.Serialization;

namespace PathHistory.Contracts;

public sealed record Request(int Version, string Id, string Command, JsonElement Payload)
{
    public const int Current = 1;
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 20,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static Request Parse(string message)
    {
        if (message.Length > 131072) throw new ArgumentException("Message exceeds the size limit.");
        var request = JsonSerializer.Deserialize<Request>(message, Json) ?? throw new ArgumentException("Message required.");
        if (request.Version != Current || request.Id is null || request.Id.Length is < 1 or > 64
            || request.Id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-'))
            || request.Command is null || request.Command.Length is < 1 or > 32 || request.Payload.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Invalid version 1 request.");
        return request;
    }

    public T Get<T>() => Payload.Deserialize<T>(Json) ?? throw new ArgumentException("Request payload is required.");
}

public sealed record Response(int Version, string Id, bool Ok, object? Result, string? Error);
public sealed record HostEvent(int Version, string Event, object? Value);
public sealed record LocationAction(long Id, string Action);
public sealed record SetFlag(long Id, bool Value);
public sealed record DeleteLocations(long[] Ids);
public sealed record Confirm(bool Confirmed);
public sealed record CollectionName(string Name);
public sealed record CollectionId(long Id);
public sealed record Membership(long Collection, long Location, bool Add);
public sealed record Transfer(string Format);
public sealed record ViewState(string Mode, string? Page, string? ActiveApplication, bool HasDialog, long Activation, bool Popup = false);
