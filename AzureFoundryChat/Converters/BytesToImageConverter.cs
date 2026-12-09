using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace AzureFoundryChat.Converters;

/// <summary>byte[] -> ảnh nhỏ để hiển thị (ConverterParameter = chiều rộng giải mã, pixel).</summary>
public class BytesToImageConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not byte[] bytes || bytes.Length == 0) return DependencyProperty.UnsetValue;
        try
        {
            using var ms = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (parameter != null && int.TryParse(parameter.ToString(), out int width) && width > 0)
                image.DecodePixelWidth = width;
            image.StreamSource = ms;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return DependencyProperty.UnsetValue;   // định dạng WPF không giải mã được (vd webp) -> để trống
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
