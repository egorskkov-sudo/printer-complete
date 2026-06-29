using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.ML.Data;

namespace CameraApp
{
    public class DetectedObject
    {
        public string Label { get; set; }
        public float Confidence { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        public double CenterX => X + Width / 2.0;
        public double CenterY => Y + Height / 2.0;
    }

    public class AIDetector : IDisposable
    {
        public AIDetector()
        {
            Console.WriteLine("   🧠 ИИ-детектор инициализирован (через MLModel1_ConsoleApp1)");
            Console.WriteLine("   ✅ Готов к работе!");
        }

        // 🔥 🔥 🔥 МЕТОД С ПОДРОБНОЙ ДИАГНОСТИКОЙ
        public List<DetectedObject> DetectAll(string imagePath, int imageWidth = 1280, int imageHeight = 720)
        {
            List<DetectedObject> results = new List<DetectedObject>();

            try
            {
                Console.WriteLine($"   📷 Анализ: {Path.GetFileName(imagePath)}");

                // 🔥 ПРОВЕРКА 1: существует ли файл
                if (!File.Exists(imagePath))
                {
                    Console.WriteLine($"   ❌ Файл не найден: {imagePath}");
                    return results;
                }

                FileInfo fi = new FileInfo(imagePath);
                Console.WriteLine($"   📄 Размер файла: {fi.Length / 1024} KB");

                // 🔥 ПРОВЕРКА 2: создаём MLImage
                MLImage mlImage;
                try
                {
                    mlImage = MLImage.CreateFromFile(imagePath);
                    Console.WriteLine($"   ✅ MLImage создан: {mlImage.Width}x{mlImage.Height}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ❌ Ошибка создания MLImage: {ex.Message}");
                    return results;
                }

                // 🔥 ПРОВЕРКА 3: создаём входные данные
                var sampleData = new MLModel1.ModelInput() { Image = mlImage };
                Console.WriteLine($"   ✅ ModelInput создан");

                // 🔥 ПРОВЕРКА 4: запускаем предсказание
                MLModel1.ModelOutput predictionResult;
                try
                {
                    Console.WriteLine($"   🤖 Запуск нейросети...");
                    predictionResult = MLModel1.Predict(sampleData);
                    Console.WriteLine($"   ✅ Предсказание получено");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ❌ Ошибка предсказания: {ex.Message}");
                    Console.WriteLine($"   🔍 StackTrace: {ex.StackTrace}");
                    return results;
                }

                // 🔥 ПРОВЕРКА 5: проверяем результат
                if (predictionResult == null)
                {
                    Console.WriteLine($"   ⚠️ predictionResult = null");
                    return results;
                }

                if (predictionResult.PredictedBoundingBoxes == null)
                {
                    Console.WriteLine($"   ⚠️ PredictedBoundingBoxes = null");
                    Console.WriteLine($"   📊 Score: {(predictionResult.Score != null ? predictionResult.Score.Length.ToString() : "null")}");
                    Console.WriteLine($"   📊 PredictedLabel: {(predictionResult.PredictedLabel != null ? predictionResult.PredictedLabel.Length.ToString() : "null")}");
                    return results;
                }

                Console.WriteLine($"   📊 Boxes: {predictionResult.PredictedBoundingBoxes.Length}");
                Console.WriteLine($"   📊 Scores: {predictionResult.Score?.Length ?? 0}");
                Console.WriteLine($"   📊 Labels: {predictionResult.PredictedLabel?.Length ?? 0}");

                if (predictionResult.PredictedLabel != null && predictionResult.PredictedLabel.Length > 0)
                {
                    var labels = predictionResult.PredictedLabel.Where(l => l != null).Take(10).ToArray();
                    if (labels.Length > 0)
                    {
                        Console.WriteLine($"   🏷️ Метки: {string.Join(", ", labels)}");
                    }
                }

                int numObjects = predictionResult.PredictedBoundingBoxes.Length / 4;
                Console.WriteLine($"   🎯 Найдено объектов: {numObjects}");

                for (int i = 0; i < numObjects; i++)
                {
                    float score = (predictionResult.Score != null && i < predictionResult.Score.Length)
                        ? predictionResult.Score[i] : 0f;

                    if (score < 0.3f)
                    {
                        Console.WriteLine($"   ⏭️ Объект #{i}: уверенность {score:P0} < 30%, пропускаю");
                        continue;
                    }

                    string label = "unknown";
                    if (predictionResult.PredictedLabel != null && i < predictionResult.PredictedLabel.Length)
                    {
                        label = predictionResult.PredictedLabel[i] ?? "unknown";
                    }

                    float xTop = predictionResult.PredictedBoundingBoxes[i * 4 + 0];
                    float yTop = predictionResult.PredictedBoundingBoxes[i * 4 + 1];
                    float xBottom = predictionResult.PredictedBoundingBoxes[i * 4 + 2];
                    float yBottom = predictionResult.PredictedBoundingBoxes[i * 4 + 3];

                    double x = xTop;
                    double y = yTop;
                    double width = xBottom - xTop;
                    double height = yBottom - yTop;

                    if (width <= 0 || height <= 0)
                    {
                        Console.WriteLine($"   ⚠️ Объект #{i}: некорректные размеры {width}x{height}");
                        continue;
                    }

                    results.Add(new DetectedObject
                    {
                        Label = label.ToLower().Trim(),
                        Confidence = score,
                        X = x,
                        Y = y,
                        Width = width,
                        Height = height
                    });

                    Console.WriteLine($"   ✅ Объект #{i}: '{label}' {score:P0} [{x:F0},{y:F0} {width:F0}x{height:F0}]");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ❌ КРИТИЧЕСКАЯ ОШИБКА: {ex.Message}");
                Console.WriteLine($"   🔍 StackTrace: {ex.StackTrace}");
            }

            return results;
        }

        public static bool SaveAnnotatedImage(string imagePath, List<DetectedObject> objects, string outputPath, string title = "")
        {
            if (!File.Exists(imagePath))
            {
                Console.WriteLine($"   ⚠️ Исходный файл не найден: {imagePath}");
                return false;
            }

            string outputDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                try
                {
                    Directory.CreateDirectory(outputDir);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ❌ Не удалось создать папку {outputDir}: {ex.Message}");
                    return false;
                }
            }

            int maxRetries = 3;
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    using (FileStream fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (Bitmap originalBitmap = new Bitmap(fs))
                    using (Bitmap bitmap = new Bitmap(originalBitmap))
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                        if (!string.IsNullOrEmpty(title))
                        {
                            using (Font titleFont = new Font("Arial", 20, FontStyle.Bold))
                            using (Brush titleBrush = new SolidBrush(Color.Yellow))
                            using (Brush shadowBrush = new SolidBrush(Color.Black))
                            {
                                g.DrawString(title, titleFont, shadowBrush, 12, 12);
                                g.DrawString(title, titleFont, titleBrush, 10, 10);
                            }
                        }

                        var sortedObjects = objects.OrderByDescending(o => o.Y).ToList();
                        List<RectangleF> occupiedLabelAreas = new List<RectangleF>();

                        foreach (var obj in sortedObjects)
                        {
                            Color boxColor;
                            switch (obj.Label.ToLower())
                            {
                                case "chip": boxColor = Color.Lime; break;
                                case "pcb": boxColor = Color.Red; break;
                                case "usb": boxColor = Color.Cyan; break;
                                default: boxColor = Color.Gray; break;
                            }

                            using (Pen pen = new Pen(boxColor, 3))
                            {
                                g.DrawRectangle(pen, (float)obj.X, (float)obj.Y, (float)obj.Width, (float)obj.Height);
                            }

                            string labelText = $"{obj.Label} {obj.Confidence:P0}";
                            using (Font font = new Font("Arial", 14, FontStyle.Bold))
                            {
                                SizeF textSize = g.MeasureString(labelText, font);
                                float labelX = (float)obj.X;
                                float labelY = (float)obj.Y - textSize.Height - 4;

                                RectangleF labelRect = new RectangleF(labelX, labelY, textSize.Width + 4, textSize.Height + 4);
                                int attempts = 0;

                                while (IsOverlapping(labelRect, occupiedLabelAreas) && attempts < 5)
                                {
                                    labelY -= (textSize.Height + 4);
                                    labelRect = new RectangleF(labelX, labelY, textSize.Width + 4, textSize.Height + 4);
                                    attempts++;
                                }

                                if (attempts >= 5)
                                {
                                    labelY = (float)obj.Y + 5;
                                    labelRect = new RectangleF(labelX, labelY, textSize.Width + 4, textSize.Height + 4);
                                }

                                occupiedLabelAreas.Add(labelRect);

                                using (Brush bgBrush = new SolidBrush(Color.FromArgb(180, boxColor)))
                                {
                                    g.FillRectangle(bgBrush, labelRect);
                                }
                                using (Brush textBrush = new SolidBrush(Color.White))
                                {
                                    g.DrawString(labelText, font, textBrush, labelX + 2, labelY + 2);
                                }
                            }

                            using (Pen pen = new Pen(boxColor, 2))
                            {
                                float cx = (float)obj.CenterX;
                                float cy = (float)obj.CenterY;
                                g.DrawLine(pen, cx - 10, cy, cx + 10, cy);
                                g.DrawLine(pen, cx, cy - 10, cx, cy + 10);
                            }
                        }

                        using (Font infoFont = new Font("Arial", 12))
                        using (Brush infoBrush = new SolidBrush(Color.White))
                        using (Brush bgBrush = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                        {
                            string info = $"Найдено объектов: {objects.Count}";
                            SizeF textSize = g.MeasureString(info, infoFont);
                            g.FillRectangle(bgBrush, 10, bitmap.Height - textSize.Height - 20, textSize.Width + 10, textSize.Height + 10);
                            g.DrawString(info, infoFont, infoBrush, 15, bitmap.Height - textSize.Height - 15);
                        }

                        using (FileStream outFs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            bitmap.Save(outFs, ImageFormat.Jpeg);
                            outFs.Flush();
                        }
                    }

                    if (File.Exists(outputPath))
                    {
                        FileInfo fi = new FileInfo(outputPath);
                        if (fi.Length > 0)
                        {
                            Console.WriteLine($"   💾 ✅ Сохранено: {Path.GetFileName(outputPath)} ({fi.Length / 1024} KB)");
                            return true;
                        }
                        else
                        {
                            Console.WriteLine($"   ⚠️ Файл пустой. Попытка #{attempt}");
                            try { File.Delete(outputPath); } catch { }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ⚠️ Ошибка сохранения (попытка #{attempt}): {ex.Message}");
                    try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
                    if (attempt < maxRetries) Thread.Sleep(500);
                }
            }

            Console.WriteLine($"   ❌ Не удалось сохранить: {Path.GetFileName(outputPath)}");
            return false;
        }

        private static bool IsOverlapping(RectangleF rect, List<RectangleF> occupied)
        {
            foreach (var occ in occupied)
            {
                if (rect.IntersectsWith(occ))
                    return true;
            }
            return false;
        }

        public void Dispose() { }
    }
}