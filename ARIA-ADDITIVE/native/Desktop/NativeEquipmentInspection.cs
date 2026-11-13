using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Aria.Additive.Core;

namespace Aria.Additive.Desktop;

internal sealed record InspectionConsentControls(Window Window,Button Allow,PasswordBox ApiKey);
public static class NativeEquipmentInspection
{
    public static EquipmentInspectionConsent? Pick(Window owner,HostEquipmentInspection lease)=>Show(owner,lease,null);
    internal static EquipmentInspectionConsent? PickForSmoke(Window owner,HostEquipmentInspection lease,Action<InspectionConsentControls> callback)=>Show(owner,lease,callback);
    private static EquipmentInspectionConsent? Show(Window owner,HostEquipmentInspection lease,Action<InspectionConsentControls>? smoke)
    {
        var window=new Window{Owner=owner,Title="ARIA · чтение параметров Klipper",Width=620,Height=590,MinWidth=480,MinHeight=400,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brush("#242931"),Foreground=Brush("#e4e7ed"),FontFamily=new FontFamily("Segoe UI"),FontSize=13};
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Aria.Additive.Desktop;component/NativeDarkControls.xaml")});
        window.SourceInitialized+=(_,_)=>{int dark=1;_=DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle,20,ref dark,sizeof(int));};
        var layout=new StackPanel{Margin=new Thickness(24)};
        void Text(string text,int size=13,string color="#e4e7ed")=>layout.Children.Add(new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,Foreground=Brush(color),Margin=new Thickness(0,0,0,14)});
        Text("Считать параметры Klipper",23);
        Text($"{lease.Target.Address}:{lease.Target.Port} · {(lease.Target.UseTls?"HTTPS":"HTTP")}",13,"#aec4e4");
        if(lease.Fixture)Text("Тестовый стенд · не реальный принтер",12,"#ffb687");
        Text("Получим версию основной MCU, активный экструдер и диаметр сопла из настроек Klipper. Это один запрос только на чтение.");
        Text("Ответ с настройками обрабатывается в памяти; в паспорте останутся только выбранные параметры. Диаметр в конфигурации не подтверждает установленное сопло.",12,"#a8b8ce");
        Text("API-ключ Moonraker · необязательно",13);
        var apiKey=new PasswordBox{MaxLength=PrinterApiKey.MaximumLength,IsEnabled=lease.CanUseApiKey,
            Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,10),Background=Brush("#191d24"),Foreground=Brush("#e4e7ed"),BorderBrush=Brush("#526078")};layout.Children.Add(apiKey);
        System.Windows.Automation.AutomationProperties.SetName(apiKey,"API-ключ Moonraker для одного чтения");
        Text(lease.CanUseApiKey?"Ключ используется только для этого чтения, не сохраняется и не передаётся в чат. Для повтора введите его заново.":
            "Для передачи ключа нужен HTTPS с действительным сертификатом. По HTTP доступно только чтение без ключа.",12,"#a8b8ce");
        var error=new TextBlock{Foreground=Brush("#ffb687"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};layout.Children.Add(error);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};layout.Children.Add(row);
        row.Children.Add(new Button{Content="Отмена",IsCancel=true,Padding=new Thickness(16,9,16,9),Margin=new Thickness(0,0,10,0)});
        var allow=new Button{Content="Считать параметры",Padding=new Thickness(16,9,16,9),Background=Brush("#ff9457"),Foreground=Brush("#191b20")};row.Children.Add(allow);
        EquipmentInspectionConsent? consent=null;var validationError="";
        var watch=Stopwatch.StartNew();void Validate(){allow.IsEnabled=DateTimeOffset.UtcNow>=lease.CreatedAt&&DateTimeOffset.UtcNow<lease.ExpiresAt&&watch.Elapsed<lease.ExpiresAt-lease.CreatedAt;
            error.Text=allow.IsEnabled?validationError:"Срок разрешения истёк. Закройте окно и повторите чтение.";}
        apiKey.PasswordChanged+=(_,_)=>{validationError="";Validate();};
        allow.Click+=(_,_)=>{Validate();if(!allow.IsEnabled)return;
            try{using var password=apiKey.SecurePassword;consent=new(password.Length==0?null:PrinterApiKey.Create(password));window.DialogResult=true;}
            catch(PolicyException e){validationError=e.Message;Validate();}};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};timer.Tick+=(_,_)=>Validate();window.Loaded+=(_,_)=>{Validate();timer.Start();};window.Closed+=(_,_)=>timer.Stop();
        window.Content=new ScrollViewer{Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        if(smoke is not null)window.ContentRendered+=(_,_)=>smoke(new(window,allow,apiKey));
        try{if(window.ShowDialog()==true)return consent;consent?.Dispose();return null;}
        catch{consent?.Dispose();throw;}finally{apiKey.Clear();}
    }
    private static SolidColorBrush Brush(string color)=>(SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
}
