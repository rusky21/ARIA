using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

namespace Aria.Additive.Desktop;

// Smoke access is host-internal and used only by the explicit --smoke-test fixture.
internal sealed record EquipmentReviewControls(Window Window,ComboBox NozzleMode,TextBox Nozzle,
    ComboBox MaterialMode,TextBox Material,CheckBox Acknowledgement,Button Save);

public static class NativeEquipmentReview
{
    public static EquipmentReviewSelection? Pick(Window owner,HostEquipmentReview lease)=>Show(owner,lease,null);
    internal static EquipmentReviewSelection? PickForSmoke(Window owner,HostEquipmentReview lease,Action<EquipmentReviewControls> callback)=>Show(owner,lease,callback);
    private sealed record Field(string Key,ComboBox Mode,TextBox Value);
    private static EquipmentReviewSelection? Show(Window owner,HostEquipmentReview lease,Action<EquipmentReviewControls>? smoke)
    {
        EquipmentReviewSelection? selected=null;
        var maximumHeight=Math.Max(460,SystemParameters.WorkArea.Height-48);
        var window=new Window{Owner=owner,Title="ARIA · уточнить паспорт",Width=660,Height=Math.Min(790,maximumHeight),MinWidth=500,MinHeight=460,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brush("#242931"),Foreground=Brush("#e4e7ed"),FontFamily=new FontFamily("Segoe UI"),FontSize=13};
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Aria.Additive.Desktop;component/NativeDarkControls.xaml")});
        window.SourceInitialized+=(_,_)=>{int dark=1;_=DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle,20,ref dark,sizeof(int));};
        var root=new DockPanel{Margin=new Thickness(24)};
        var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var acknowledgement=new CheckBox{Margin=new Thickness(0,12,0,12),Foreground=window.Foreground,Content=new TextBlock{
            Text="Я сверил выбранные сведения с оборудованием или маркировкой материала.",TextWrapping=TextWrapping.Wrap,MaxWidth=530}};
        AutomationProperties.SetName(acknowledgement,"Подтверждаю проверку сведений");footer.Children.Add(acknowledgement);
        var error=new TextBlock{Foreground=Brush("#ffb687"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};footer.Children.Add(error);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(buttons);
        var cancel=new Button{Content="Отмена",IsCancel=true,Padding=new Thickness(16,9,16,9),Margin=new Thickness(0,0,10,0)};
        var save=new Button{Content="Сохранить сведения",IsEnabled=false,Padding=new Thickness(16,9,16,9),Background=Brush("#ff9457"),Foreground=Brush("#191b20")};
        buttons.Children.Add(cancel);buttons.Children.Add(save);
        var content=new StackPanel();root.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Text(content,"Уточнить сведения",23);
        Text(content,$"{lease.Target.Address}:{lease.Target.Port} · {(lease.Target.Protocol=="moonraker"?"Moonraker":"OctoPrint")} · кандидат сервиса",12,"#aec4e4");
        if(lease.Fixture)Text(content,"Тестовый loopback · не реальный принтер",12,"#ffb687");
        Text(content,"Если параметр неизвестен или неприменим, оставьте «Не менять». Изменяются только выбранные поля; сведения устройства не удаляются.");
        Text(content,"Сведения актуальны до 2 минут в пределах сетевого сеанса и хранятся в памяти. Модель принтера и разрешение на печать этим не устанавливаются.",12,"#a8b8ce");
        var passport=lease.Passport;
        var configured=passport.Facts.Single(f=>f.Key=="configured-nozzle-diameter-mm");
        if(configured.State is "reported" or "confirmed"&&configured.Value?.Number is {} diameter)
            Text(content,$"В настройках Klipper: {diameter.ToString("R",CultureInfo.InvariantCulture)} мм. Это не проверка фактически установленного сопла.",12,"#aec4e4");
        Field AddField(string key,string title,string hint)
        {
            var fact=passport.Facts.Single(f=>f.Key==key);
            var card=new StackPanel{Margin=new Thickness(14)};
            content.Children.Add(new Border{Child=card,Background=Brush("#20252d"),BorderBrush=Brush("#465063"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,0,14)});
            Text(card,title,15);
            var state=fact.State switch{"unknown"=>"Не определено","stale"=>"Срок сведений истёк","conflict"=>"Есть противоречие","reported"=>"Сообщено устройством","reference"=>"Из каталога",_=>"Подтверждено"};
            Text(card,state+(fact.Value is {} value?" · "+Format(value,key):""),12,"#aec4e4");
            if(fact.Evidence.Length>0){var evidence=new StackPanel();foreach(var e in fact.Evidence)Text(evidence,
                $"{e.SourceId} · {Format(e.Value,key)} · {e.ObservedAt.ToLocalTime():HH:mm:ss}"+(e.IsCurrent?"":" · отозвано"),11,"#a8b8ce");
                card.Children.Add(new Expander{Header="Источники снимка",Content=evidence,Foreground=window.Foreground,Margin=new Thickness(0,0,0,10)});}
            var mode=new ComboBox{MinHeight=34,Margin=new Thickness(0,0,0,10)};
            var own=fact.Evidence.SingleOrDefault(e=>e.SourceId==EquipmentReviewFields.OperatorSource);
            mode.Items.Add(new ComboBoxItem{Content="Не менять"});mode.Items.Add(new ComboBoxItem{Content="Подтвердить значение"});
            mode.Items.Add(new ComboBoxItem{Content="Отозвать своё подтверждение",IsEnabled=own is not null});mode.SelectedIndex=0;card.Children.Add(mode);
            var input=new TextBox{Text=own is null?"":Format(own.Value,key,false),MaxLength=key=="nozzle-diameter-mm"?16:100,MinHeight=34,
                Background=Brush("#191b20"),Foreground=window.Foreground,BorderBrush=Brush("#536078"),Padding=new Thickness(8),IsEnabled=false};
            AutomationProperties.SetName(mode,title+" · действие");AutomationProperties.SetName(input,title+" · значение");card.Children.Add(input);
            Text(card,hint,11,"#a8b8ce");return new(key,mode,input);
        }
        var nozzle=AddField("nozzle-diameter-mm","Сопло · FFF","Диаметр в мм, например 0,4. Поле относится к установленному соплу, а не к настройке слайсера.");
        var material=AddField("loaded-material-id","Материал в принтере","Код фактического материала, например pla, petg или pa-cf. Это обозначение материала, а не проверенный профиль печати.");
        var elapsed=Stopwatch.StartNew();
        bool Expired()=>DateTimeOffset.UtcNow<lease.CreatedAt||DateTimeOffset.UtcNow>=lease.ExpiresAt||elapsed.Elapsed>=lease.ExpiresAt-lease.CreatedAt;
        EquipmentReviewSelection Read()
        {
            var changes=new List<EquipmentFactInput>();
            foreach(var field in new[]{nozzle,material}){
                if(field.Mode.SelectedIndex==0)continue;
                if(field.Mode.SelectedIndex==2){changes.Add(new(field.Key,null));continue;}
                if(field.Mode.SelectedIndex!=1)throw new PolicyException("EQUIPMENT_REVIEW_INPUT","Выберите действие для поля.");
                changes.Add(new(field.Key,field.Key=="nozzle-diameter-mm"?EquipmentReviewFields.Nozzle(field.Value.Text):EquipmentReviewFields.Material(field.Value.Text)));
            }
            return new(acknowledgement.IsChecked==true,changes.ToArray());
        }
        void Validate()
        {
            foreach(var field in new[]{nozzle,material}){field.Value.IsEnabled=field.Mode.SelectedIndex==1;field.Value.Visibility=field.Value.IsEnabled?Visibility.Visible:Visibility.Collapsed;}
            save.IsEnabled=false;error.Text="";
            if(Expired()){error.Text="Срок окна истёк. Закройте его, обновите паспорт и повторите уточнение.";return;}
            try{var input=Read();save.IsEnabled=input.Acknowledged&&input.Changes.Length>0;}
            catch(PolicyException e){error.Text=e.Message;}
        }
        foreach(var field in new[]{nozzle,material}){field.Mode.SelectionChanged+=(_,_)=>Validate();field.Value.TextChanged+=(_,_)=>Validate();}
        acknowledgement.Checked+=(_,_)=>Validate();acknowledgement.Unchecked+=(_,_)=>Validate();
        save.Click+=(_,_)=>{Validate();if(!save.IsEnabled)return;selected=Read();window.DialogResult=true;};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};timer.Tick+=(_,_)=>Validate();
        window.Loaded+=(_,_)=>{Validate();timer.Start();nozzle.Mode.Focus();};window.Closed+=(_,_)=>timer.Stop();
        window.Content=root;
        if(smoke is not null)window.ContentRendered+=(_,_)=>smoke(new(window,nozzle.Mode,nozzle.Value,material.Mode,material.Value,acknowledgement,save));
        return window.ShowDialog()==true?selected:null;
    }
    private static void Text(Panel parent,string text,double size=13,string? color=null)=>parent.Children.Add(new TextBlock{Text=text,FontSize=size,
        Foreground=color is null?Brush("#e4e7ed"):Brush(color),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});
    private static string Format(EquipmentFactValue value,string key,bool unit=true)=>value.Text??value.Number!.Value.ToString("R",CultureInfo.InvariantCulture)+(unit&&key=="nozzle-diameter-mm"?" мм":"");
    private static SolidColorBrush Brush(string color)=>(SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
}
