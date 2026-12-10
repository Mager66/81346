using ELPROCAD.View.Resources.Library.ValueConverters.Base;
using System.Globalization;
using System.Windows;

namespace ELPROCAD.View.Resources.Library.ValueConverters
{
    /// <summary>
    /// A converter that takes in a boolean and returns a <see cref="Visibility"/>
    /// </summary>
    public class BoolToVisibilityConverter : BaseValueConverter<BoolToVisibilityConverter>
    {
        public Visibility TrueValue { get; set; }
        public Visibility FalseValue { get; set; }

        public BoolToVisibilityConverter()
        {
            TrueValue = Visibility.Visible;
            FalseValue = Visibility.Collapsed;
        }

        public override object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (parameter != null)
                return (bool)value ? Visibility.Visible : Visibility.Hidden;
            else
                return (bool)value ? TrueValue : FalseValue;

        }

        // Never gonna happen
        public override object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }
}
