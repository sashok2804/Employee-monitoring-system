// Utils/ImageUtils.cs
using System.Drawing;
using System.Drawing.Imaging;

namespace EmployeeMonitoringServer.Utils;

public static class ImageUtils
{
	/// <summary>
	/// Компрессия изображения с заданным качеством
	/// </summary>
	public static byte[] CompressImage(byte[] imageData, long quality = 75)
	{
		try
		{
			using var inputStream = new MemoryStream(imageData);
			using var image = Image.FromStream(inputStream);
			using var outputStream = new MemoryStream();

			var jpegCodec = ImageCodecInfo.GetImageDecoders()
				.First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

			var encoderParams = new EncoderParameters(1);
			encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);

			image.Save(outputStream, jpegCodec, encoderParams);
			return outputStream.ToArray();
		}
		catch (Exception ex)
		{
			Console.WriteLine($"Error compressing image: {ex.Message}");
			return imageData; // Return original if compression fails
		}
	}

	/// <summary>
	/// Создание миниатюры изображения
	/// </summary>
	public static byte[] CreateThumbnail(byte[] imageData, int maxWidth = 200, int maxHeight = 150)
	{
		try
		{
			using var inputStream = new MemoryStream(imageData);
			using var originalImage = Image.FromStream(inputStream);

			// Вычисляем новые размеры с сохранением пропорций
			var ratioX = (double)maxWidth / originalImage.Width;
			var ratioY = (double)maxHeight / originalImage.Height;
			var ratio = Math.Min(ratioX, ratioY);

			var newWidth = (int)( originalImage.Width * ratio );
			var newHeight = (int)( originalImage.Height * ratio );

			using var thumbnail = new Bitmap(newWidth, newHeight);
			using var graphics = Graphics.FromImage(thumbnail);

			graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
			graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;

			graphics.DrawImage(originalImage, 0, 0, newWidth, newHeight);

			using var outputStream = new MemoryStream();
			var jpegCodec = ImageCodecInfo.GetImageDecoders()
				.First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

			var encoderParams = new EncoderParameters(1);
			encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 80L);

			thumbnail.Save(outputStream, jpegCodec, encoderParams);
			return outputStream.ToArray();
		}
		catch (Exception ex)
		{
			Console.WriteLine($"Error creating thumbnail: {ex.Message}");
			return GeneratePlaceholderThumbnail(maxWidth, maxHeight);
		}
	}

	/// <summary>
	/// Генерация placeholder изображения
	/// </summary>
	public static byte[] GeneratePlaceholderThumbnail(int width = 200, int height = 150)
	{
		try
		{
			using var bitmap = new Bitmap(width, height);
			using var graphics = Graphics.FromImage(bitmap);

			// Заливаем фон серым цветом
			graphics.Clear(Color.LightGray);

			// Рисуем иконку камеры
			using var pen = new Pen(Color.DarkGray, 2);
			using var brush = new SolidBrush(Color.DarkGray);

			var centerX = width / 2;
			var centerY = height / 2;
			var iconSize = Math.Min(width, height) / 4;

			graphics.DrawRectangle(pen, centerX - iconSize, centerY - iconSize / 2, iconSize * 2, iconSize);
			graphics.DrawEllipse(pen, centerX - iconSize / 2, centerY - iconSize / 2, iconSize, iconSize);

			using var outputStream = new MemoryStream();
			bitmap.Save(outputStream, ImageFormat.Jpeg);
			return outputStream.ToArray();
		}
		catch
		{
			return new byte[0];
		}
	}

	/// <summary>
	/// Получение информации об изображении
	/// </summary>
	public static ImageInfo GetImageInfo(byte[] imageData)
	{
		try
		{
			using var stream = new MemoryStream(imageData);
			using var image = Image.FromStream(stream);

			return new ImageInfo
			{
				Width = image.Width,
				Height = image.Height,
				Format = image.RawFormat.ToString(),
				SizeBytes = imageData.Length,
				IsValid = true
			};
		}
		catch (Exception ex)
		{
			return new ImageInfo
			{
				Width = 0,
				Height = 0,
				Format = "Unknown",
				SizeBytes = imageData.Length,
				IsValid = false,
				ErrorMessage = ex.Message
			};
		}
	}

	/// <summary>
	/// Проверка валидности изображения
	/// </summary>
	public static bool IsValidImage(byte[] imageData)
	{
		if (imageData == null || imageData.Length == 0)
			return false;

		try
		{
			using var stream = new MemoryStream(imageData);
			using var image = Image.FromStream(stream);
			return image.Width > 0 && image.Height > 0;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Конвертация изображения в Base64
	/// </summary>
	public static string ToBase64(byte[] imageData, string mimeType = "image/jpeg")
	{
		if (imageData == null || imageData.Length == 0)
			return string.Empty;

		var base64 = Convert.ToBase64String(imageData);
		return $"data:{mimeType};base64,{base64}";
	}

	/// <summary>
	/// Конвертация Base64 в изображение
	/// </summary>
	public static byte[] FromBase64(string base64String)
	{
		try
		{
			if (string.IsNullOrEmpty(base64String))
				return new byte[0];

			// Убираем префикс data:image/...;base64, если он есть
			if (base64String.StartsWith("data:"))
			{
				var commaIndex = base64String.IndexOf(',');
				if (commaIndex >= 0)
					base64String = base64String.Substring(commaIndex + 1);
			}

			return Convert.FromBase64String(base64String);
		}
		catch (Exception ex)
		{
			Console.WriteLine($"Error converting from Base64: {ex.Message}");
			return new byte[0];
		}
	}
}

public class ImageInfo
{
	public int Width { get; set; }
	public int Height { get; set; }
	public string Format { get; set; } = string.Empty;
	public long SizeBytes { get; set; }
	public bool IsValid { get; set; }
	public string? ErrorMessage { get; set; }

	public string SizeFormatted
	{
		get
		{
			if (SizeBytes < 1024)
				return $"{SizeBytes} B";
			if (SizeBytes < 1024 * 1024)
				return $"{SizeBytes / 1024:F1} KB";
			return $"{SizeBytes / ( 1024 * 1024 ):F1} MB";
		}
	}

	public string Resolution => $"{Width}x{Height}";
}