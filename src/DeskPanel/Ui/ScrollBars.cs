using System.Windows;
using System.Windows.Markup;

namespace DeskPanel.Ui;

/// <summary>全局细滚动条 + 跟随皮肤的提示气泡，避免系统那条白色大滚动条和白色 tooltip。</summary>
internal static class ScrollBars
{
    private const string Xaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style TargetType="{x:Type ScrollBar}">
    <Setter Property="Width" Value="6"/>
    <Setter Property="MinWidth" Value="6"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type ScrollBar}">
          <Grid Background="Transparent">
            <Track x:Name="PART_Track" IsDirectionReversed="True">
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType="{x:Type Thumb}">
                      <Border CornerRadius="3" Background="{DynamicResource SkinScrollThumb}"/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="{x:Type ToolTip}">
    <Setter Property="OverridesDefaultStyle" Value="True"/>
    <Setter Property="HasDropShadow" Value="False"/>
    <Setter Property="Padding" Value="9,5"/>
    <Setter Property="FontFamily" Value="{DynamicResource SkinFontUi}"/>
    <Setter Property="FontSize" Value="11"/>
    <Setter Property="Foreground" Value="{DynamicResource SkinTooltipFg}"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type ToolTip}">
          <Border Background="{DynamicResource SkinTooltipBg}"
                  BorderBrush="{DynamicResource SkinTooltipBorder}"
                  BorderThickness="1"
                  CornerRadius="{DynamicResource SkinTooltipRadius}"
                  Padding="{TemplateBinding Padding}">
            <ContentPresenter/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>
""";

    public static void Apply(Application app)
    {
        try
        {
            var dictionary = (ResourceDictionary)XamlReader.Parse(Xaml);
            app.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = dictionary[typeof(System.Windows.Controls.Primitives.ScrollBar)];
            app.Resources[typeof(System.Windows.Controls.ToolTip)] = dictionary[typeof(System.Windows.Controls.ToolTip)];
        }
        catch (Exception ex)
        {
            try { Log.Write("styles: " + ex.Message); } catch { }
        }
    }
}
