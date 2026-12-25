using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PclDarkPatch
{
    /// <summary>
    /// Runtime companion for the patched Plain Craft Launcher 2.
    /// It only fixes colors that are hardcoded in XAML/code and cannot be reached
    /// through the application's named brush resources.
    /// </summary>
    public static class DarkPatch
    {
        private static bool _applied;
        private static readonly Dictionary<uint, Color> BackgroundMap = CreateBackgroundMap();
        private static readonly Dictionary<uint, Color> ForegroundMap = CreateForegroundMap();

        private static string LogPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PclDarkPatch.log"); }
        }

        private static void Log(string message)
        {
            try
            {
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch
            {
            }
        }

        private static Dictionary<uint, Color> CreateBackgroundMap()
        {
            var map = new Dictionary<uint, Color>();
            // White/light hardcoded surfaces: ComboBox popup, ContextMenu, Slider popup, message boxes.
            map[0xFFFFFFFF] = Color.FromArgb(255, 30, 32, 36);
            map[0xFFFBFBFB] = Color.FromArgb(255, 30, 32, 36);
            map[0xFFDDDDDD] = Color.FromArgb(221, 30, 32, 36);
            map[0xDDDDDDDD] = Color.FromArgb(221, 30, 32, 36);
            // MyCard's semi-transparent white card background (fallback if the IL patch is not applied).
            map[0xF5FFFFFF] = Color.FromArgb(242, 30, 32, 36);
            // Tiny black tag backgrounds used by download/instance list items.
            map[0x11000000] = Color.FromArgb(34, 255, 255, 255);
            map[0x0A000000] = Color.FromArgb(34, 255, 255, 255);
            return map;
        }

        private static Dictionary<uint, Color> CreateForegroundMap()
        {
            var map = new Dictionary<uint, Color>();
            // RAM labels are hardcoded to Black in the RAM usage card.
            map[0xFF000000] = Color.FromArgb(255, 230, 230, 230);
            // Secondary text inside message boxes.
            map[0xFF5C5C5C] = Color.FromArgb(255, 176, 176, 176);
            return map;
        }

        public static void Apply()
        {
            if (_applied) return;
            _applied = true;
            try
            {
                EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
                    new RoutedEventHandler(OnElementLoaded));
            }
            catch (Exception ex)
            {
                Log("RegisterClassHandler failed: " + ex);
            }
            try
            {
                var app = Application.Current;
                if (app == null) return;

                // PageLaunchLeft uses ColorObjectGray2 as a drop-shadow color. Keep it dark even
                // though the gray brush palette itself is inverted.
                app.Resources["ColorObjectGray2"] = Color.FromRgb(0, 0, 0);
                // Dark text used on the white selected top-bar pill.
                app.Resources["ColorBrushPillText"] = new SolidColorBrush(Color.FromRgb(24, 36, 52));
            }
            catch (Exception ex)
            {
                Log("Resource override failed: " + ex);
            }
            try
            {
                var app = Application.Current;
                if (app == null) return;
                // ToolTips are not styled by PCL, so they would stay white in dark mode.
                var toolTipStyle = new Style(typeof(ToolTip));
                toolTipStyle.Setters.Add(new Setter(Control.BackgroundProperty, ToBrush(0xFF1E2024)));
                toolTipStyle.Setters.Add(new Setter(Control.ForegroundProperty, ToBrush(0xFFE6E6E6)));
                toolTipStyle.Setters.Add(new Setter(Control.BorderBrushProperty, ToBrush(0xFF3A3D44)));
                toolTipStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
                toolTipStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
                app.Resources[typeof(ToolTip)] = toolTipStyle;
            }
            catch (Exception ex)
            {
                Log("ToolTip style failed: " + ex);
            }
        }

        private static void OnElementLoaded(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element == null) return;
            try
            {
                FixBackground(element);
                FixForeground(element);
            }
            catch (Exception ex)
            {
                Log("OnElementLoaded failed: " + ex);
            }
        }

        private static void FixBackground(FrameworkElement element)
        {
            if (element.GetType().Name == "MyRadioButton") return; // selected top-bar pill stays white; its text is patched dark
            var border = element as Border;
            if (border != null)
            {
                border.Background = MapBrush(border.Background, BackgroundMap);
                return;
            }
            var panel = element as Panel;
            if (panel != null)
            {
                panel.Background = MapBrush(panel.Background, BackgroundMap);
                return;
            }
            var control = element as Control;
            if (control != null)
            {
                control.Background = MapBrush(control.Background, BackgroundMap);
            }
        }

        private static void FixForeground(FrameworkElement element)
        {
            var text = element as TextBlock;
            if (text != null)
            {
                text.Foreground = MapBrush(text.Foreground, ForegroundMap);
                return;
            }
            var control = element as Control;
            if (control != null)
            {
                control.Foreground = MapBrush(control.Foreground, ForegroundMap);
            }
        }

        private static Brush MapBrush(Brush brush, Dictionary<uint, Color> map)
        {
            var solid = brush as SolidColorBrush;
            if (solid == null) return brush;
            Color c = solid.Color;
            uint key = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
            Color replacement;
            if (map.TryGetValue(key, out replacement))
            {
                return new SolidColorBrush(replacement);
            }
            return brush;
        }

        private static uint ToUInt(Color c)
        {
            return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        }

        private static SolidColorBrush ToBrush(uint argb)
        {
            return new SolidColorBrush(Color.FromArgb(
                (byte)((argb >> 24) & 0xFF),
                (byte)((argb >> 16) & 0xFF),
                (byte)((argb >> 8) & 0xFF),
                (byte)(argb & 0xFF)));
        }
    }
}
