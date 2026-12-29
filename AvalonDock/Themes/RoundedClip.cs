/************************************************************************
   AvalonDock

   This program is provided to you under the terms of the Microsoft Public
   License (Ms-PL) as published at https://opensource.org/licenses/MS-PL
 ************************************************************************/

using System;
using System.Windows;
using System.Windows.Media;

namespace AvalonDock.Themes
{
	/// <summary>
	/// Скруглённая обрезка содержимого док-панели.
	/// <para>
	/// <see cref="System.Windows.Controls.Border"/> со <c>CornerRadius</c> рисует скруглённые фон и рамку,
	/// но детей не обрезает: содержимое панели (дерево проектов, таблица журнала, чат) закрывало бы
	/// скруглённые углы. Здесь элементу выставляется <see cref="UIElement.Clip"/> в виде скруглённого
	/// прямоугольника по его фактическому размеру — плита панели остаётся скруглённой при любом контенте.
	/// </para>
	/// </summary>
	public static class RoundedClip
	{
		/// <summary>Радиус скругления в DIP. 0 — обрезки нет.</summary>
		public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
			"Radius",
			typeof(double),
			typeof(RoundedClip),
			new FrameworkPropertyMetadata(0d, OnRadiusChanged));

		/// <summary>Задаёт радиус скруглённой обрезки элементу.</summary>
		public static void SetRadius(DependencyObject element, double value)
		{
			if (element == null) throw new ArgumentNullException(nameof(element));
			element.SetValue(RadiusProperty, value);
		}

		/// <summary>Возвращает радиус скруглённой обрезки элемента.</summary>
		public static double GetRadius(DependencyObject element)
		{
			if (element == null) throw new ArgumentNullException(nameof(element));
			return (double)element.GetValue(RadiusProperty);
		}

		private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var element = d as FrameworkElement;
			if (element == null) return;

			element.SizeChanged -= OnSizeChanged;
			if ((double)e.NewValue > 0d) element.SizeChanged += OnSizeChanged;

			Apply(element);
		}

		private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
		{
			Apply(sender as FrameworkElement);
		}

		private static void Apply(FrameworkElement element)
		{
			if (element == null) return;

			double radius = GetRadius(element);
			if (radius <= 0d || element.ActualWidth <= 0d || element.ActualHeight <= 0d)
			{
				element.Clip = null;
				return;
			}

			var clip = new RectangleGeometry(
				new Rect(0d, 0d, element.ActualWidth, element.ActualHeight),
				radius,
				radius);
			clip.Freeze();
			element.Clip = clip;
		}
	}
}
