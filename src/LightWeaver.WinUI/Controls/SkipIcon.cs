using System.Globalization;
using LightWeaver.WinUI.Theme;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace LightWeaver.WinUI.Controls;

/// <summary>A skip back or skip forward icon showing the set seconds: the icon font's arrow over the
/// number, since Segoe Fluent Icons only draws back 10 and forward 30.</summary>
public sealed partial class SkipIcon : Grid
{
    private const double ArrowHeight = 0.47;
    private const double DigitsTop = 0.5;
    private const double DigitsHeight = 0.436;
    private const double DigitsCapHeight = 0.7;

    private readonly FontIcon _arrow = new() { Style = Ui.Resource<Style>("LwIcon"), Glyph = Icons.SkipBack10, IsTextScaleFactorEnabled = false, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _digits = new()
    {
        TextLineBounds = TextLineBounds.Tight,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        IsTextScaleFactorEnabled = false,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top,
    };
    private double _size = 16;
    private bool _forward;
    private int _seconds = 10;

    public SkipIcon()
    {
        FlowDirection = FlowDirection.LeftToRight;
        AutomationProperties.SetAccessibilityView(_digits, AccessibilityView.Raw);
        Children.Add(_arrow);
        Children.Add(_digits);
        Apply();
    }

    /// <summary>The icon's edge in pixels, as a <see cref="FontIcon"/>'s font size.</summary>
    public double Size { get => _size; set { _size = value; Apply(); } }

    public bool Forward { get => _forward; set { _forward = value; Apply(); } }

    public int Seconds { get => _seconds; set { _seconds = value; Apply(); } }

    private void Apply()
    {
        Width = Height = _size;
        _arrow.FontSize = _size;
        _arrow.Glyph = _forward ? Icons.SkipForward30 : Icons.SkipBack10;
        _arrow.Clip = new RectangleGeometry { Rect = new Rect(0, 0, _size, _size * ArrowHeight) };
        _digits.FontSize = _size * DigitsHeight / DigitsCapHeight;
        _digits.Margin = new Thickness(0, _size * DigitsTop, 0, 0);
        _digits.Text = _seconds.ToString(CultureInfo.InvariantCulture);
    }
}
