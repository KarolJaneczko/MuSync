using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MuSync.Views;

internal static class ViewTransitions
{
    private static readonly Duration EnterDuration = new(TimeSpan.FromMilliseconds(190));
    private static readonly Duration LeaveDuration = new(TimeSpan.FromMilliseconds(110));

    private static readonly IEasingFunction Easing = new CubicEase { EasingMode = EasingMode.EaseOut };

    extension(UIElement element)
    {
        public void SlideIn(double fromX = 0, double fromY = 0)
        {
            var transform = new TranslateTransform(fromX, fromY);
            element.RenderTransform = transform;
            element.Visibility = Visibility.Visible;

            element.BeginAnimation(UIElement.OpacityProperty, Animate(0, 1, EnterDuration));
            transform.BeginAnimation(TranslateTransform.XProperty, Animate(fromX, 0, EnterDuration));
            transform.BeginAnimation(TranslateTransform.YProperty, Animate(fromY, 0, EnterDuration));
        }

        public void FadeOut()
        {
            var animation = Animate(element.Opacity, 0, LeaveDuration);

            animation.Completed += (_, _) =>
            {
                if (element.Opacity <= 0.01)
                {
                    element.Visibility = Visibility.Collapsed;
                }
            };

            element.BeginAnimation(UIElement.OpacityProperty, animation);
        }
    }

    private static DoubleAnimation Animate(double from, double to, Duration duration) => new(from, to, duration)
    {
        EasingFunction = Easing,
    };
}