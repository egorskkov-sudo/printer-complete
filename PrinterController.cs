using System;
using System.IO.Ports;
using System.Threading;

namespace CameraApp
{
    public class PrinterController : IDisposable
    {
        private SerialPort _port;

        public PrinterController(string portName, int baudRate = 115200)
        {
            _port = new SerialPort(portName, baudRate);
            _port.ReadTimeout = 5000;
            _port.WriteTimeout = 2000;
            _port.Open();
            Thread.Sleep(2000);
            _port.DiscardInBuffer();
        }

        private void SendGCode(string command)
        {
            Console.WriteLine($"   [G-код]: {command}");
            _port.WriteLine(command);

            try
            {
                string response = _port.ReadLine();
                int counter = 0;
                while (!response.Trim().Equals("ok", StringComparison.OrdinalIgnoreCase))
                {
                    response = _port.ReadLine();
                    counter++;
                    if (counter > 200) throw new TimeoutException("Принтер не отвечает 'ok'");
                }
            }
            catch (TimeoutException ex)
            {
                Console.WriteLine($"   ⚠️ {ex.Message}");
            }
        }

        public void Home()
        {
            SendGCode("G90");
            SendGCode("G28");
            Console.WriteLine("   ⏳ Ожидание остановки принтера...");
            Thread.Sleep(3000);
        }

        public void MoveTo(double x, double y, double z, int feedrate = 3000)
        {
            x = Math.Max(0, Math.Min(350, x));
            y = Math.Max(0, Math.Min(350, y));

            // 🔥 ИСПРАВЛЕНО: УБРАНО ограничение минимума Z!
            // Теперь принтер может опускаться до 0 мм (ограничение только по максимуму 400)
            // Безопасность обеспечивается в Program.cs через minZ
            z = Math.Max(0, Math.Min(400, z));

            SendGCode($"G1 X{x:F2} Y{y:F2} Z{z:F2} F{feedrate}");
            Thread.Sleep(1000);
        }

        public void Dispose()
        {
            _port?.Close();
            _port?.Dispose();
        }
    }
}