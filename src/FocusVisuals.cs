using System;
using System.Windows;

namespace DeskShelf
{
    // Themed controls can supply their own FocusVisualStyle and bypass the
    // application FocusVisualStyleKey. A local null also covers those templates.
    internal static class FocusVisuals
    {
        static bool installed;
        internal static void Install()
        {
            if(installed)return;installed=true;
            EventManager.RegisterClassHandler(typeof(FrameworkElement),FrameworkElement.LoadedEvent,new RoutedEventHandler(Loaded),true);
        }
        static void Loaded(object sender,RoutedEventArgs args)
        {var element=sender as FrameworkElement;if(element!=null)element.SetValue(FrameworkElement.FocusVisualStyleProperty,null);}
    }
}
