using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace DeskShelf
{
    internal sealed class BackupChoiceView
    {
        internal ComboBox Select;
        internal CheckBox LayoutOnly;
        internal TextBlock Summary;
        internal static BackupChoiceView Add(Panel panel,FrameworkElement theme,System.Collections.Generic.IList<ConfigurationBackup> backups)
        {
            var result=new BackupChoiceView();result.Select=new ComboBox{Height=38,Margin=new Thickness(10,0,10,8),ItemsSource=backups,SelectedIndex=backups.Count>0 ? 0 : -1,MaxDropDownHeight=220};panel.Children.Add(result.Select);
            result.Summary=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,0,10,10)};result.Summary.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");panel.Children.Add(result.Summary);
            Action update=delegate{var selected=result.Select.SelectedItem as ConfigurationBackup;result.Select.ToolTip=selected==null ? null : selected.Time.ToString("yyyy-MM-dd HH:mm:ss")+" · "+selected.Kind;result.Summary.Text=selected==null ? "暂无可用备份，可导入以前导出的配置。" : "窗格："+String.Join("、",selected.State.Boxes.Take(5).Select(b=>b.DisplayName))+(selected.State.Boxes.Count>5 ? "…" : "");};result.Select.SelectionChanged+=delegate{update();};update();
            result.LayoutOnly=new CheckBox{Content="仅恢复窗格布局",IsChecked=true,Style=(Style)theme.FindResource("SettingToggle"),ToolTip="恢复位置、大小、折叠和锁定状态，保留当前窗格名称及收纳内容"};panel.Children.Add(result.LayoutOnly);return result;
        }
    }
    internal sealed partial class MainCenter
    {
        internal void OpenBackups(string status=null)
        {
            SettingsCategory="备份与恢复";SettingsControls.Clear();var panel=Find<StackPanel>("CategoryContent");panel.Children.Clear();Find<TextBlock>("CategoryTitle").Text="备份与恢复";
            Label(panel,"保存窗格、映射与布局配置。真实文件请另外备份。"+ (status==null ? "" : "\n"+status));
            Action(panel,"立即备份",delegate{try{foreach(var pane in app.Windows)pane.Remember();ConfigurationBackups.Create(Program.Store,app.State);OpenBackups("已创建手动备份。");}catch(Exception error){OpenBackups("备份未完成："+error.Message);}});
            Action(panel,"导出配置…",delegate
            {
                if(app.Busy)return;app.ModalDepth++;
                try{var picker=new SaveFileDialog{Filter="DeskShelf 配置 (*.json)|*.json",FileName="DeskShelf-备份-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json",AddExtension=true,DefaultExt=".json",OverwritePrompt=true};if(picker.ShowDialog(Window)==true){if(FileActions.Same(picker.FileName,Program.Store.FileName) || FileActions.Same(picker.FileName,Program.Store.FileName+".bak") || FileActions.Same(picker.FileName,Program.Store.FileName+".last-good"))throw new IOException("请另存为新的备份文件，保留软件正在使用的配置。");foreach(var pane in app.Windows)pane.Remember();File.WriteAllBytes(picker.FileName,ConfigurationBackups.Bytes(app.State));OpenBackups("配置已导出。");}}
                catch(Exception error){OpenBackups("导出未完成："+error.Message);}finally{app.ModalDepth--;}
            });
            Divider(panel);Label(panel,"选择恢复点");var backups=ConfigurationBackups.List(Program.Store);
            var choices=BackupChoiceView.Add(panel,Window,backups);var select=choices.Select;var layout=choices.LayoutOnly;SettingsControls["BackupSelect"]=select;SettingsControls["RestoreLayoutOnly"]=layout;
            Action(panel,"恢复选中备份…",async delegate{var selected=select.SelectedItem as ConfigurationBackup;if(selected!=null)await app.RestoreBackup(selected.Path,layout.IsChecked==true,selected.State);});
            Action(panel,"导入配置文件…",async delegate
            {
                if(app.Busy || app.ModalDepth>0)return;string path=null;app.ModalDepth++;
                try{var picker=new OpenFileDialog{Filter="DeskShelf 配置 (*.json)|*.json",CheckFileExists=true,Title="选择 DeskShelf 配置备份"};if(picker.ShowDialog(Window)==true)path=picker.FileName;}finally{app.ModalDepth--;}
                if(path!=null)await app.RestoreBackup(path,layout.IsChecked==true);
            });
            Label(panel,"恢复前会自动保存当前配置。恢复配置不会移动、覆盖或还原真实文件。");ShowCategory(true);
        }
    }
    internal sealed partial class ShelfApp
    {
        internal async System.Threading.Tasks.Task RestoreBackup(string path,bool layoutOnly,ShelfState prepared=null)
        {
            if(Busy || Exiting || ModalDepth>0)return;
            foreach(var pane in Windows){if(pane.FileNameEditing && !pane.EndFileNameEdit(true))return;if(pane.NameEditing && !pane.EndNameEdit(true))return;}ModalDepth++;
            try
            {
                var snapshot=prepared ?? ConfigurationBackups.Read(Program.Store,path);
                string description=layoutOnly ? "恢复与当前窗格对应的位置、大小和锁定状态。" : "用备份中的 "+snapshot.Boxes.Count+" 个窗格替换当前配置，清空旧撤销记录。";
                if(!await DesktopUi.Confirm(Center.Window,layoutOnly ? "恢复窗格布局" : "恢复收纳配置",description+"\n恢复前自动备份当前配置。真实文件保留原位。","恢复"))return;
                foreach(var pane in Windows)pane.Remember();saveTimer.Stop();SetBusy(true);string safety;
                var restored=ConfigurationBackups.Restore(Program.Store,State,snapshot,layoutOnly,out safety);Program.State=restored;
                foreach(var pane in Windows.ToArray())pane.Destroy();Windows.Clear();SetBusy(false);RestoreMonitorLayouts();foreach(var box in State.Boxes)AddWindow(box);
                if(Windows.Count==0)OpenMain();Center.OpenSettings();Center.OpenBackups("已恢复；原配置已保存为“恢复前备份”。");
            }
            catch(Exception error){if(Center!=null)Center.OpenBackups("恢复未完成："+error.Message);}
            finally{if(Busy)SetBusy(false);ModalDepth--;}
        }
    }
}
