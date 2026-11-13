using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aria.Additive.Core;

namespace Aria.Additive.Desktop;

public static class NativeDiscoveryPicker
{
    public static HostNetworkSelection? PickNetwork(Window owner,IHostNetworkInventory inventory)
    {
        var adapters=inventory.Read().Where(a=>a.Selectable).ToArray();HostNetworkSelection? selected=null;
        var window=new Window{Owner=owner,Title="ARIA · сеть для mDNS",Width=650,Height=440,MinWidth=520,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Brush("#242931"),Foreground=Brush("#e4e7ed"),FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Aria.Additive.Desktop;component/NativeDarkControls.xaml")});
        window.SourceInitialized+=(_,_)=>{var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;int dark=1;_=DwmSetWindowAttribute(handle,20,ref dark,sizeof(int));};
        var layout=new StackPanel{Margin=new Thickness(24)};
        layout.Children.Add(new TextBlock{Text="Найти сервисы в сети",FontSize=23,Margin=new Thickness(0,0,0,16)});
        layout.Children.Add(new TextBlock{Text="Выберите интерфейс. За две секунды запросим объявления OctoPrint и Moonraker через mDNS. Перебора IP и отправки файлов нет.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
        var list=new ComboBox{MinHeight=36,Margin=new Thickness(0,0,0,16)};
        foreach(var a in adapters)list.Items.Add(a.Name+" · "+a.Address+"/"+a.PrefixLength);list.SelectedIndex=adapters.Length>0?0:-1;layout.Children.Add(list);
        layout.Children.Add(new TextBlock{Text="Разрешение действует 5 минут. После поиска можно отдельно проверить выбранный сервис без авторизации. Модель, сопло и материал остаются неизвестными.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
        var error=new TextBlock{Text=adapters.Length==0?"Нет подходящего активного частного IPv4-интерфейса.":"",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#ffb687"),Margin=new Thickness(0,0,0,12)};layout.Children.Add(error);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        row.Children.Add(new Button{Content="Отмена",IsCancel=true,Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,0,10,0)});
        var approve=new Button{Content="Разрешить поиск",IsDefault=true,IsEnabled=adapters.Length>0,Padding=new Thickness(16,8,16,8),Background=Brush("#ff9457"),Foreground=Brush("#191b20")};
        approve.Click+=(_,_)=>{try{if(list.SelectedIndex<0)return;var a=adapters[list.SelectedIndex];var value=new HostNetworkSelection(a.InterfaceId,a.Address);_=NetworkScopeAuthority.AuthorizeNetwork(value,inventory);selected=value;window.DialogResult=true;}catch(PolicyException e){error.Text=e.Message;}};
        row.Children.Add(approve);layout.Children.Add(row);window.Content=new ScrollViewer{Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};return window.ShowDialog()==true?selected:null;
    }
    public static HostDiscoverySelection? Pick(Window owner, IHostNetworkInventory inventory)
        => PickCore(owner, inventory, null);
    internal static void PreviewForSmoke(Window owner, IHostNetworkInventory inventory, Action<Window> observe)
        => PickCore(owner, inventory, observe);
    private static HostDiscoverySelection? PickCore(Window owner, IHostNetworkInventory inventory, Action<Window>? observe)
    {
        var adapters = inventory.Read().Where(a => a.Selectable).ToArray(); HostDiscoverySelection? selected = null;
        var window = new Window { Owner = owner, Title = "ARIA · область опроса оборудования", Width = 650, Height = 650,
            MinWidth = 520, MinHeight = 550, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#242931"), Foreground = Brush("#e4e7ed"), FontFamily = new FontFamily("Segoe UI"), FontSize = 14 };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Aria.Additive.Desktop;component/NativeDarkControls.xaml") });
        window.SourceInitialized += (_,_) => { var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;int dark=1;_=DwmSetWindowAttribute(handle,20,ref dark,sizeof(int)); };
        var layout = new StackPanel { Margin = new Thickness(24) };
        void Text(string text, double size = 13) => layout.Children.Add(new TextBlock { Text = text, FontSize = size,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12), Foreground = window.Foreground });
        Text("Выберите сеть и адреса", 23);
        Text("Проверим только эти адреса. Модель принтера, сопло и материал из версии сервиса не определяются.");
        Text("Локальный интерфейс");
        var network = new ComboBox { Margin = new Thickness(0,0,0,16), MinHeight = 34 };
        foreach (var adapter in adapters) network.Items.Add(adapter.Name + " · " + adapter.Address + "/" + adapter.PrefixLength);
        network.SelectedIndex = adapters.Length > 0 ? 0 : -1; layout.Children.Add(network);
        Text("IPv4 устройств · до 8 адресов, по одному в строке");
        var addresses = new TextBox { AcceptsReturn = true, Height = 90, MaxLength = 256, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brush("#191b20"), Foreground = window.Foreground, Padding = new Thickness(8), Margin = new Thickness(0,0,0,16) };
        layout.Children.Add(addresses);
        Text("Протокол и порт");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,16) };
        var protocol = new ComboBox { Width = 200, MinHeight = 34 };
        protocol.Items.Add("OctoPrint"); protocol.Items.Add("Moonraker"); protocol.SelectedIndex = 0;
        var port = new TextBox { Width = 80, Text = "80", MaxLength = 5, Margin = new Thickness(10,0,16,0), Padding = new Thickness(6), Background = Brush("#191b20"), Foreground = window.Foreground };
        var tls = new CheckBox { Content = "HTTPS", VerticalAlignment = VerticalAlignment.Center, Foreground = window.Foreground };
        protocol.SelectionChanged += (_, _) => port.Text = protocol.SelectedIndex == 0 ? "80" : "7125";
        row.Children.Add(protocol); row.Children.Add(port); row.Children.Add(tls); layout.Children.Add(row);
        Text("Адреса должны принадлежать выбранной подсети. Компьютер, шлюзы, network/broadcast исключены. Область действует 5 минут; опрос запускается отдельной кнопкой в приложении.");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#ffb687"), Margin = new Thickness(0,0,0,14) };
        if (adapters.Length == 0) error.Text = "Нет активного Ethernet/Wi-Fi интерфейса с частным IPv4 и маской /8–30. IPv6, tunnel и /31–32 пока не поддерживаются.";
        layout.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Отмена", IsCancel = true, Padding = new Thickness(16,8,16,8), Margin = new Thickness(0,0,10,0) };
        var approve = new Button { Content = "Выбрать область", IsEnabled = adapters.Length > 0, IsDefault = true,
            Padding = new Thickness(16,8,16,8), Background = Brush("#ff9457"), Foreground = Brush("#191b20") };
        approve.Click += (_, _) => {
            try {
                if (network.SelectedIndex < 0 || !int.TryParse(port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPort))
                    throw new PolicyException("DISCOVERY_SCOPE_REJECTED", "Выберите интерфейс и порт 1–65535.");
                var adapter = adapters[network.SelectedIndex];
                var parts = addresses.Text.Split(['\r','\n',' ',',',';','\t'], StringSplitOptions.RemoveEmptyEntries);
                var input = new HostDiscoverySelection(adapter.InterfaceId, adapter.Address, parts, parsedPort, tls.IsChecked == true,
                    protocol.SelectedIndex == 0 ? PrinterServiceProtocol.OctoPrint : PrinterServiceProtocol.Moonraker);
                _ = NetworkScopeAuthority.Authorize(input, inventory);
                selected = input; window.DialogResult = true;
            } catch (PolicyException e) { error.Text = e.Message; }
        };
        actions.Children.Add(cancel); actions.Children.Add(approve); layout.Children.Add(actions);
        window.Content = new ScrollViewer { Content = layout, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (observe is not null) window.Loaded += (_, _) => { try { window.UpdateLayout(); observe(window); } finally { window.DialogResult=false; } };
        return window.ShowDialog() == true ? selected : null;
    }
    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window,int attribute,ref int value,int size);
}
