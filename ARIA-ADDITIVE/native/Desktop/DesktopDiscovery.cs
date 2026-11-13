using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

namespace Aria.Additive.Desktop;

public sealed record PreparedEquipmentInspection(HostEquipmentInspection Lease,bool Approved);
public sealed class EquipmentInspectionConsent(PrinterApiKey? key=null) : IDisposable
{
    internal PrinterApiKey? Key {get;}=key;
    public void Dispose()=>Key?.Dispose();
}

public sealed class WindowsNetworkInventory : IHostNetworkInventory
{
    public HostNetworkAdapter[] Read()
    {
        try {
            var result = new List<HostNetworkAdapter>(); var interfaces = NetworkInterface.GetAllNetworkInterfaces();
            if (interfaces.Length > 64) throw Unavailable();
            foreach (var nic in interfaces) {
                var properties = nic.GetIPProperties();
                var gateways = properties.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Select(g => g.Address.ToString()).Distinct().ToArray();
                foreach (var address in properties.UnicastAddresses) {
                    if (!NetworkScopeAuthority.Private(address.Address)) continue;
                    var mask = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(address.IPv4Mask.GetAddressBytes());
                    var prefix = System.Numerics.BitOperations.LeadingZeroCount(~mask);
                    var selectable = nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 &&
                        prefix is >= 8 and <= 30 && mask == uint.MaxValue << (32-prefix);
                    var name = new string(nic.Name.Where(c => !char.IsControl(c)).Take(120).ToArray()); if (name.Length == 0) name = "Локальная сеть";
                    result.Add(new(nic.Id, name, address.Address.ToString(), prefix, gateways.ToArray(), selectable));
                    if (result.Count > 64) throw Unavailable();
                }
            }
            return result.ToArray();
        } catch (NetworkInformationException) { throw Unavailable(); }
    }
    private static PolicyException Unavailable() => new("DISCOVERY_NETWORK_UNAVAILABLE", "Не удалось получить ограниченный список локальных интерфейсов.");
}

public sealed class DesktopDiscovery : IDisposable
{
    private readonly DiscoveryWorkspace workspace;
    private readonly MdnsWorkspace mdns;
    private readonly Func<System.Windows.Window, HostDiscoverySelection?> picker;
    private readonly bool watch;
    private readonly Func<System.Windows.Window,HostNetworkSelection?> networkPicker;
    private readonly Func<System.Windows.Window,HostEquipmentReview,EquipmentReviewSelection?> reviewPicker;
    private readonly Func<System.Windows.Window,HostEquipmentInspection,EquipmentInspectionConsent?> inspectionPicker;
    public event Action? Changed;
    public DesktopDiscovery(IHostNetworkInventory? inventory = null, Func<System.Windows.Window, HostDiscoverySelection?>? picker = null, bool fixtures = false,
        IMdnsChannelFactory? mdnsChannels=null,Func<System.Windows.Window,HostNetworkSelection?>? networkPicker=null,
        Func<System.Windows.Window,HostEquipmentReview,EquipmentReviewSelection?>? reviewPicker=null,
        Func<System.Windows.Window,HostEquipmentInspection,EquipmentInspectionConsent?>? inspectionPicker=null)
    {
        var source = inventory ?? new WindowsNetworkInventory(); workspace = new(source, fixtures);
        mdns=new(source,fixtures,mdnsChannels);this.networkPicker=networkPicker??(owner=>NativeDiscoveryPicker.PickNetwork(owner,source));
        this.picker = picker ?? (owner => NativeDiscoveryPicker.Pick(owner, source)); watch = !fixtures;
        this.reviewPicker=reviewPicker??NativeEquipmentReview.Pick;
        this.inspectionPicker=inspectionPicker??NativeEquipmentInspection.Pick;
        if (watch) { NetworkChange.NetworkAddressChanged += AddressChanged; NetworkChange.NetworkAvailabilityChanged += AvailabilityChanged; }
    }
    private void AddressChanged(object? sender, EventArgs e) => NotifyNetworkChanged();
    private void AvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => NotifyNetworkChanged();
    public void NotifyNetworkChanged() { workspace.NetworkChanged();mdns.NetworkChanged(); Changed?.Invoke(); }
    private void RequireIdle(){workspace.RequireIdle();mdns.RequireIdle();}
    public DiscoveryScopeDescriptor? Configure(System.Windows.Window owner) { RequireIdle(); var input = picker(owner); if(input is null)return null;RequireIdle();return workspace.Configure(input); }
    public DiscoveryState State() => workspace.State();
    public EquipmentPassport Passport(EquipmentPassportRequest request) => workspace.Passport(request);
    public EquipmentPassport? Review(System.Windows.Window owner,EquipmentReviewRequest request)
    {
        RequireIdle();var lease=workspace.BeginReview(request);
        try{var input=reviewPicker(owner,lease);if(input is null)return null;mdns.RequireIdle();return workspace.CommitReview(lease,input);}
        finally{workspace.EndReview(lease);}
    }
    public PreparedEquipmentInspection PrepareInspection(System.Windows.Window owner,EquipmentInspectRequest request)
    {RequireIdle();var lease=workspace.BeginInspection(request);try{using var consent=inspectionPicker(owner,lease);mdns.RequireIdle();
        if(consent?.Key is {} key)workspace.SetInspectionApiKey(lease,key);return new(lease,consent is not null);}catch{workspace.AbandonInspection(lease);throw;}}
    public Task<EquipmentInspectReport> InspectAsync(PreparedEquipmentInspection input,CancellationToken token)=>workspace.InspectAsync(input.Lease,input.Approved,token);
    public bool CancelInspection(Guid id)=>workspace.CancelInspection(id);
    public Task<DiscoveryScanReport> ScanAsync(DiscoveryScanRequest request, CancellationToken token) {RequireIdle();return workspace.ScanAsync(request,token);}
    public bool Cancel(Guid id) => workspace.Cancel(id);
    public MdnsState MdnsState()=>mdns.State();
    public MdnsScopeDescriptor? ConfigureMdns(System.Windows.Window owner){RequireIdle();var input=networkPicker(owner);if(input is null)return null;RequireIdle();return mdns.Configure(input);}
    public Task<MdnsBrowseReport> BrowseAsync(MdnsBrowseRequest input,CancellationToken token){RequireIdle();return mdns.BrowseAsync(input,token);}
    public bool CancelBrowse(Guid id)=>mdns.Cancel(id);
    public DiscoveryScopeDescriptor Adopt(MdnsAdoptRequest input){RequireIdle();return workspace.Configure(mdns.Adopt(input));}
    public void Dispose() {
        if (watch) { NetworkChange.NetworkAddressChanged -= AddressChanged; NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged; }
        workspace.Dispose();
        mdns.Dispose();
    }
}
