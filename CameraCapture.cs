using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using AForge.Video;
using AForge.Video.DirectShow;

namespace CameraApp
{
    public class CameraCapture : IDisposable
    {
        private VideoCaptureDevice _camera;
        private Bitmap _photo;
        private readonly ManualResetEvent _isPhotoReady = new ManualResetEvent(false);

        public CameraCapture()
        {
            Console.WriteLine("   📷 Поиск USB-камер...");
            var devices = new FilterInfoCollection(FilterCategory.VideoInputDevice);

            if (devices.Count == 0)
                throw new Exception("USB-камеры не найдены!");

            if (devices.Count == 1)
            {
                _camera = new VideoCaptureDevice(devices[0].MonikerString);
                Console.WriteLine($"   ✅ Выбрана камера: {devices[0].Name}");
            }
            else
            {
                Console.WriteLine("   Найдено несколько камер:");
                for (int i = 0; i < devices.Count; i++)
                    Console.WriteLine($"   [{i + 1}] {devices[i].Name}");

                int selectedIndex = 0;
                bool isValidInput = false;
                while (!isValidInput)
                {
                    Console.Write($"   Введите номер камеры (1-{devices.Count}): ");
                    string input = Console.ReadLine();
                    if (int.TryParse(input, out selectedIndex) && selectedIndex >= 1 && selectedIndex <= devices.Count)
                    {
                        isValidInput = true;
                        selectedIndex--;
                    }
                    else
                        Console.WriteLine("   ❌ Неверный ввод.");
                }
                _camera = new VideoCaptureDevice(devices[selectedIndex].MonikerString);
                Console.WriteLine($"   ✅ Выбрана камера: {devices[selectedIndex].Name}");
            }
            _camera.NewFrame += OnNewFrame;
        }

        private void OnNewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            _photo = (Bitmap)eventArgs.Frame.Clone();
            _isPhotoReady.Set();
        }

        public string CaptureAndSave(string folderPath)
        {
            _isPhotoReady.Reset();
            Thread.Sleep(1000);
            _camera.Start();
            Console.WriteLine("   📸 Делаем снимок...");
            bool success = _isPhotoReady.WaitOne(8000);
            _camera.SignalToStop();
            _camera.WaitForStop();

            if (!success || _photo == null)
            {
                Console.WriteLine("   ❌ Камера не прислала кадр.");
                return null;
            }

            try
            {
                Directory.CreateDirectory(folderPath);
                string fileName = $"capture_{DateTime.Now:yyyyMMdd_HHmmss}.jpg";
                string fullPath = Path.Combine(folderPath, fileName);
                _photo.Save(fullPath, ImageFormat.Jpeg);
                Console.WriteLine($"   ✅ Фото сохранено: {fullPath}");
                return fullPath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ❌ Ошибка сохранения: {ex.Message}");
                return null;
            }
        }

        public void Dispose()
        {
            if (_camera != null)
            {
                if (_camera.IsRunning) { _camera.SignalToStop(); _camera.WaitForStop(); }
                _camera = null;
            }
            _photo?.Dispose();
            _isPhotoReady?.Dispose();
        }
    }
}