using System.Net;
using System.Net.Sockets;

namespace Aria.Additive.Core;

// These types belong to the trusted native picker, never to a renderer payload.
public sealed record HostNetworkAdapter(string InterfaceId, string Name, string Address, int PrefixLength, string[] Gateways, bool Selectable = true);
public interface IHostNetworkInventory { HostNetworkAdapter[] Read(); }
public sealed record HostDiscoverySelection(string InterfaceId, string SourceAddress, string[] Addresses,
    int Port, bool UseTls, PrinterServiceProtocol Protocol);
public sealed record AuthorizedNetworkScope(HostNetworkAdapter Adapter, LocalPrinterProbeScope Scope);
public sealed record HostNetworkSelection(string InterfaceId, string SourceAddress);
public sealed record HostNetworkAccess(HostNetworkAdapter Adapter, string[] ExcludedAddresses);

public static class NetworkScopeAuthority
{
    public static AuthorizedNetworkScope Authorize(HostDiscoverySelection selection, IHostNetworkInventory inventory, bool fixtures = false)
    {
        ArgumentNullException.ThrowIfNull(selection); ArgumentNullException.ThrowIfNull(inventory);
        if (selection.InterfaceId is not { Length: > 0 and <= 256 } || selection.Addresses is not { Length: > 0 and <= 8 } ||
            selection.Port is < 1 or > 65535 || !Enum.IsDefined(selection.Protocol)) throw Denied();
        var access=AuthorizeNetwork(new(selection.InterfaceId,selection.SourceAddress),inventory,fixtures);
        var adapter=access.Adapter;var source=CanonicalAddress(adapter.Address);
        var endpoints = new List<PrinterProbeEndpoint>();
        foreach (var text in selection.Addresses) {
            var address = CanonicalAddress(text);
            if(!AllowsPeer(access,address,fixtures))throw Denied();
            endpoints.Add(new(address, selection.Port, selection.UseTls, selection.Protocol));
        }
        return new(adapter, new(endpoints, fixtures, source));
    }

    public static HostNetworkAccess AuthorizeNetwork(HostNetworkSelection selection,IHostNetworkInventory inventory,bool fixtures=false)
    {
        ArgumentNullException.ThrowIfNull(selection);ArgumentNullException.ThrowIfNull(inventory);
        if(selection.InterfaceId is not {Length:>0 and <=256})throw Denied();
        var adapters = inventory.Read();
        if (adapters.Length > 64 || adapters.Any(a => a is null || a.InterfaceId is not { Length: > 0 and <= 256 } ||
            a.Name is not { Length: > 0 and <= 120 } || a.Name.Any(char.IsControl) || a.Gateways is null || a.Gateways.Length > 16)) throw Denied();
        var matches = adapters.Where(a => a.InterfaceId == selection.InterfaceId && a.Address == selection.SourceAddress).ToArray();
        if (matches.Length != 1) throw Denied();
        var adapter = matches[0]; var source = CanonicalAddress(adapter.Address);
        if (!adapter.Selectable || adapter.PrefixLength is < 8 or > 30 || !Private(source, fixtures)) throw Denied();
        var mask = uint.MaxValue << (32 - adapter.PrefixLength); var network = Number(source) & mask; var broadcast = network | ~mask;
        if (Number(source) == network || Number(source) == broadcast) throw Denied();
        var excluded = adapters.Select(a => CanonicalAddress(a.Address).ToString()).Concat(adapters.SelectMany(a => a.Gateways).Select(g => CanonicalAddress(g).ToString())).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return new(adapter with{Gateways=adapter.Gateways.ToArray()},excluded);
    }

    public static bool AllowsPeer(HostNetworkAccess access,IPAddress address,bool fixtures=false)
    {
        if(!access.Adapter.Selectable || access.Adapter.PrefixLength is <8 or >30 || !Private(address,fixtures))return false;
        var source=CanonicalAddress(access.Adapter.Address);var mask=uint.MaxValue<<(32-access.Adapter.PrefixLength);
        var network=Number(source)&mask;var value=Number(address);var broadcast=network|~mask;
        var fixture=fixtures && source.Equals(IPAddress.Loopback) && address.Equals(IPAddress.Loopback);
        return (value&mask)==network && value!=network && value!=broadcast && (!access.ExcludedAddresses.Contains(address.ToString(),StringComparer.Ordinal)||fixture);
    }

    public static IPAddress CanonicalAddress(string text)
    {
        if (text is not { Length: >= 7 and <= 15 } || !IPAddress.TryParse(text, out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork || address.ToString() != text) throw Denied();
        return address;
    }
    public static bool Private(IPAddress address, bool fixtures = false)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || fixtures && address.Equals(IPAddress.Loopback);
    }
    private static uint Number(IPAddress address) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());
    private static PolicyException Denied() => new("DISCOVERY_SCOPE_REJECTED", "Выберите до 8 явных IPv4 в выбранной локальной подсети. Адреса компьютера, шлюз, адрес сети и broadcast исключены.");
}
