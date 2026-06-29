# printer-complete

завершенная работа с принтером

ии настроен на поиск зеленой платы с 4 USB и 3 2R2 
подключаешь принтер 
в диспетчере устройств узнай com принтера 
в program.cs найдите string printerPort = "COM9"; и "COM9" замените на свой COM
запустите
если нужно обучить ии еще чемуто надо скачать labelimg закинуть фотки в папку data зайти в приложение и выберите dir как data(в которую вы закинули те фото) выделяйте объекты и не забудте что с програмой выдоётся файл .txt в который надо будет писать название обекта в столбик
потом в папке consoleApp1 выберите вверхную строчку и введите cmd потом напешите там python yolo_to_coco.py и все
также вам надо будеть поменять размеры принтера 1. Границы для центрирования (мягкие ограничения)
Найдите эти строки в начале класса Program:
// 🔥 ГРАНИЦЫ РАБОЧЕЙ ОБЛАСТИ ДЛЯ ЦЕНТРИРОВАНИЯ
static double minX = 10.0;
static double maxX = 340.0;
static double minY = 10.0;
static double maxY = 340.0;
Измените значения maxX и maxY на реальные размеры вашего стола (например, 220x220 для Ender 3).
2. Аппаратные лимиты принтера (жёсткие ограничения)
Найдите метод MoveCameraTo в конце файла:

static void MoveCameraTo(PrinterController printer, double targetCamX, double targetCamY, double z, int feedrate = 3000)
   
double nozzleX = targetCamX - camOffsetX;
 double nozzleY = targetCamY - camOffsetY;
    
  // 🔥 АППАРАТНЫЕ ЛИМИТЫ ПРИНТЕРА
    nozzleX = Math.Max(0, Math.Min(350, nozzleX));  // ← Измените 350 на макс. X вашего принтера
    nozzleY = Math.Max(0, Math.Min(350, nozzleY));  // ← Измените 350 на макс. Y вашего принтера
    
  printer.MoveTo(nozzleX, nozzleY, z, feedrate);
