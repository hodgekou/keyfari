// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>This project's repository, and the author's other projects in a block of their own.</summary>
internal static class AboutPane
{
    private static readonly Geometry StarGeometry = Freeze(Geometry.Parse(
        "M 12,2 L 15.09,8.26 L 22,9.27 L 17,14.14 L 18.18,21.02 L 12,17.77 L 5.82,21.02 L 7,14.14 L 2,9.27 L 8.91,8.26 Z"));

    private static readonly Geometry ExternalLinkGeometry = Freeze(Geometry.Parse(
        "M 7,17 L 17,7 M 9,7 L 17,7 L 17,15"));

    private static readonly Geometry SpinnerGeometry = Freeze(Geometry.Parse(
        "M 12,3 A 9,9 0 1 1 3,12"));

    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        yield return Ui.Card(
            ProductCatalog.Own.Name,
            Ui.Row(
                ProductCatalog.Own.Name,
                Tr(ProductCatalog.Own.Tagline),
                Ui.Text(Tr("Version {0}", context.App.Updater.CurrentVersion), 12, secondary: true)),
            SupportRow(context));

        // A card of its own, so the other projects are not taken for parts of Keyfari.
        yield return Ui.Card(
            Tr("More from hodgekou"),
            [
                .. ProductCatalog.Siblings.Select(ProductRow),
                LinkRow(Tr("All projects by hodgekou"), ProductCatalog.ShortAddress(ProductCatalog.AuthorProfile), ProductCatalog.AuthorProfile),
            ]);
    }

    private static UIElement SupportRow(PaneContext context)
    {
        var star = context.App.GitHubStar;
        var gold = StarGoldBrush();

        var primaryLabel = star.IsStarring
            ? Tr("Starring…")
            : star.HasStarred
                ? Tr("Starred")
                : Tr("Star on GitHub");

        UIElement icon;
        System.Windows.Shapes.Path? starPath = null;
        ScaleTransform? starScale = null;
        if (star.IsStarring)
        {
            icon = SpinnerIcon(gold);
        }
        else
        {
            (icon, starPath, starScale) = StarIcon(gold, filled: star.HasStarred);
        }

        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(icon);
        var text = new TextBlock { Text = primaryLabel, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(text);

        var starButton = new Button
        {
            Content = content,
            Padding = new Thickness(12, 4, 12, 4),
            MinHeight = 30,
            IsEnabled = !star.IsStarring,
            ToolTip = ProductCatalog.ShortAddress(ProductCatalog.Own.Repository),
        };
        AutomationProperties.SetName(starButton, primaryLabel);
        starButton.Click += (_, _) => star.StarOrOpen();

        if (!star.IsStarring && !star.HasStarred && starPath is not null && starScale is not null)
        {
            starButton.MouseEnter += (_, _) => AnimateStarHover(starPath, starScale, gold, hovering: true);
            starButton.MouseLeave += (_, _) => AnimateStarHover(starPath, starScale, gold, hovering: false);
        }

        var openButton = new Button
        {
            Content = ExternalLinkIcon(),
            Padding = new Thickness(8, 4, 8, 4),
            MinWidth = 30,
            MinHeight = 30,
            Margin = new Thickness(6, 0, 0, 0),
            ToolTip = Tr("Open repository in browser"),
        };
        AutomationProperties.SetName(openButton, Tr("Open repository in browser"));
        openButton.Click += (_, _) => star.OpenRepositoryInBrowser();

        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(starButton);
        controls.Children.Add(openButton);

        var detail = star.JustStarred
            ? Tr("Thanks! Starred Keyfari on GitHub.")
            : Tr("Enjoying Keyfari? A GitHub star helps others discover it.");
        return Ui.Row(Tr("Support Keyfari"), detail, controls);
    }

    private static (UIElement Element, System.Windows.Shapes.Path Path, ScaleTransform Scale) StarIcon(Brush gold, bool filled)
    {
        var scale = new ScaleTransform(1, 1);
        var path = new System.Windows.Shapes.Path
        {
            Data = StarGeometry,
            Stroke = gold,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = filled ? gold : Brushes.Transparent,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return (path, path, scale);
    }

    private static void AnimateStarHover(System.Windows.Shapes.Path path, ScaleTransform scale, Brush gold, bool hovering)
    {
        path.Fill = hovering ? gold : Brushes.Transparent;
        var target = hovering ? 1.12 : 1.0;
        if (!SystemParameters.ClientAreaAnimation)
        {
            scale.ScaleX = target;
            scale.ScaleY = target;
            return;
        }
        var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private static UIElement SpinnerIcon(Brush gold)
    {
        var rotate = new RotateTransform();
        var path = new System.Windows.Shapes.Path
        {
            Data = SpinnerGeometry,
            Stroke = gold,
            StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = rotate,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (SystemParameters.ClientAreaAnimation)
        {
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(850)) { RepeatBehavior = RepeatBehavior.Forever };
            rotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }
        return path;
    }

    private static UIElement ExternalLinkIcon()
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = ExternalLinkGeometry,
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 13,
            Height = 13,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };
        path.SetResourceReference(Shape.StrokeProperty, "TextFillColorPrimaryBrush");
        return path;
    }

    private static SolidColorBrush StarGoldBrush()
    {
        var isDark = Ui.ThemeBrush("TextFillColorPrimaryBrush", Brushes.Black) is SolidColorBrush text
            && (0.2126 * text.Color.R + 0.7152 * text.Color.G + 0.0722 * text.Color.B) > 128;
        var brush = isDark
            ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
            : new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
        brush.Freeze();
        return brush;
    }

    private static Geometry Freeze(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private static UIElement ProductRow(Product product) => LinkRow(product.Name, Tr(product.Tagline), product.Repository);

    /// <summary>A title and an explanation, with a button that opens the address in the browser.</summary>
    private static UIElement LinkRow(string title, string detail, string address)
    {
        var button = Ui.Button(Tr("View on GitHub"), () => Links.Open(address));
        button.ToolTip = ProductCatalog.ShortAddress(address);
        // Every row has the same button, so a screen reader is told which project each one opens.
        AutomationProperties.SetName(button, $"{Tr("View on GitHub")}: {title}");
        return Ui.Row(title, detail, button);
    }
}
