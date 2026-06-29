using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace CameraApp
{
    class Program
    {
        static double camOffsetX = 0.0;
        static double camOffsetY = 30.0;

        static bool invertX = false;
        static bool invertY = false;

        //  СМЕЩЕНИЕ КРЕСТИКА ОТ ЦЕНТРА BOUNDING BOX
        // Измерено по фото: крестик смещён примерно на +10px по X и +5px по Y от центра рамки
        static double crossOffsetPxX = 10.0;
        static double crossOffsetPxY = 5.0;

        static string processedUsbsFile = @"C:\CameraPhotos\processed_usb.txt";
        static string processedPcbsFile = @"C:\CameraPhotos\processed_pcb.txt";

        static string annotatedFolder = @"C:\CameraPhotos\Annotated";
        static string centeringFolder = @"C:\CameraPhotos\Annotated\Centering";
        static string approachFolder = @"C:\CameraPhotos\Annotated\Approach";
        static string finalFolder = @"C:\CameraPhotos\Annotated\Final";

        static void Main(string[] args)
        {
            string printerPort = "COM9";
            string targetFolder = @"C:\CameraPhotos";
            double scaleMmPerPx = 0.19;
            double centerX = 207.0;
            double centerY = 180.0;
            int cameraWidth = 1280;
            int cameraHeight = 720;

            double safeZ = 150.0;
            double minZ = 20.0;
            double stepZ = 10.0;

            int photoCount = 3;
            int maxUsbsToProcess = 4;
            int maxPcbsToProcess = 3;
            int maxCenteringAttempts = 3;
            int maxCenteringIterations = 10;
            double centeringToleranceMm = 2.0;

            try
            {
                Directory.CreateDirectory(targetFolder);
                Directory.CreateDirectory(annotatedFolder);
                Directory.CreateDirectory(centeringFolder);
                Directory.CreateDirectory(approachFolder);
                Directory.CreateDirectory(finalFolder);

                for (int i = 1; i <= maxUsbsToProcess; i++)
                {
                    Directory.CreateDirectory(Path.Combine(finalFolder, $"usb{i}"));
                }

                for (int i = 1; i <= maxPcbsToProcess; i++)
                {
                    Directory.CreateDirectory(Path.Combine(finalFolder, $"pcb{i}"));
                }

                if (File.Exists(processedUsbsFile)) File.Delete(processedUsbsFile);
                if (File.Exists(processedPcbsFile)) File.Delete(processedPcbsFile);

                Console.WriteLine("1. Инициализация оборудования и ИИ...");
                using var printer = new PrinterController(printerPort);
                using var camera = new CameraCapture();
                using var aiDetector = new AIDetector();

                Console.WriteLine("2. Парковка принтера (G28)...");
                printer.Home();
                Thread.Sleep(3000);

                Console.WriteLine($"\n✅ Масштаб: {scaleMmPerPx} мм/пиксель");
                Console.WriteLine($"📁 Папки для финальных фото:");
                for (int i = 1; i <= maxUsbsToProcess; i++)
                {
                    Console.WriteLine($"   📂 {finalFolder}\\usb{i}\\");
                }
                for (int i = 1; i <= maxPcbsToProcess; i++)
                {
                    Console.WriteLine($"   📂 {finalFolder}\\pcb{i}\\");
                }
                Console.WriteLine($"🔌 Максимум USB: {maxUsbsToProcess}");
                Console.WriteLine($"🔌 Максимум PCB: {maxPcbsToProcess}");
                Console.WriteLine("🎯 Метки: chip=плата, usb=USB-порт, pcb=трансформатор");

                Console.WriteLine("\n⏳ Ожидание 2 секунды перед началом сканирования...");
                Thread.Sleep(2000);

                // === ШАГ 1: ПОИСК ПЛАТЫ ===
                var searchPoints = new (double X, double Y)[]
                {
                    (centerX - 70, centerY - 80),
                    (centerX + 70, centerY - 80),
                    (centerX + 70, centerY + 80),
                    (centerX - 70, centerY + 80)
                };

                TargetInfo boardResult = null;
                (double X, double Y) camFoundAt = (0, 0);

                Console.WriteLine("\n🔍 СКАНИРОВАНИЕ СЕКТОРОВ ДЛЯ ПОИСКА ПЛАТЫ (chip)...");
                foreach (var point in searchPoints)
                {
                    Console.WriteLine($"\n   📡 Сканирую сектор: X={point.X}, Y={point.Y}");
                    MoveCameraTo(printer, point.X, point.Y, safeZ);
                    Thread.Sleep(2500);

                    List<string> sectorPhotos = new List<string>();
                    for (int i = 1; i <= photoCount; i++)
                    {
                        Console.WriteLine($"      📸 Фото #{i} из {photoCount}...");
                        string photoPath = camera.CaptureAndSave(targetFolder);
                        if (photoPath != null) sectorPhotos.Add(photoPath);
                        if (i < photoCount) Thread.Sleep(1500);
                    }

                    List<DetectedObject> sectorObjects = new List<DetectedObject>();
                    foreach (var photoPath in sectorPhotos)
                    {
                        var objects = aiDetector.DetectAll(photoPath, cameraWidth, cameraHeight);
                        sectorObjects.AddRange(objects);
                        Thread.Sleep(500);
                    }

                    if (sectorPhotos.Count > 0)
                    {
                        var unique = RemoveDuplicates(sectorObjects);
                        string annotatedPath = Path.Combine(annotatedFolder,
                            $"sector_{point.X:F0}_{point.Y:F0}_{DateTime.Now:HHmmss}.jpg");
                        AIDetector.SaveAnnotatedImage(sectorPhotos.Last(), unique, annotatedPath,
                            $"Сектор X={point.X:F0}, Y={point.Y:F0}");
                    }

                    var boards = sectorObjects.Where(o => IsBoardLabel(o.Label)).ToList();

                    if (boards.Count > 0)
                    {
                        boardResult = new TargetInfo
                        {
                            CenterPxX = boards.OrderByDescending(b => b.Width * b.Height).First().CenterX,
                            CenterPxY = boards.OrderByDescending(b => b.Width * b.Height).First().CenterY,
                            WidthPx = boards.OrderByDescending(b => b.Width * b.Height).First().Width
                        };
                        camFoundAt = point;
                        Console.WriteLine($"   ✅ ПЛАТА (chip) НАЙДЕНА в секторе X={point.X}, Y={point.Y}!");
                        break;
                    }
                }

                if (boardResult == null)
                {
                    Console.WriteLine("\n❌ Плата (chip) не найдена.");
                    Console.WriteLine("\n⏳ Ожидание 2 секунды перед выходом...");
                    Thread.Sleep(2000);
                    return;
                }

                Console.WriteLine("\n⏳ Плата найдена. Ожидание 2 секунды перед центрированием...");
                Thread.Sleep(2000);

                // === ШАГ 2: ЦЕНТРИРОВАНИЕ ПЛАТЫ ===
                Console.WriteLine("\n🎯 Попытки центрирования КАМЕРЫ к ЦЕНТРУ платы...");

                double boardAbsX = camFoundAt.X;
                double boardAbsY = camFoundAt.Y;
                bool centered = false;

                for (int attempt = 1; attempt <= maxCenteringAttempts; attempt++)
                {
                    Console.WriteLine($"\n   --- Попытка центрирования #{attempt} из {maxCenteringAttempts} ---");

                    MoveCameraTo(printer, boardAbsX, boardAbsY, safeZ);
                    Thread.Sleep(2000);

                    string checkPhoto = camera.CaptureAndSave(targetFolder);
                    if (checkPhoto == null) continue;

                    var checkObjects = aiDetector.DetectAll(checkPhoto, cameraWidth, cameraHeight);

                    string annotatedPath = Path.Combine(annotatedFolder,
                        $"center_attempt_{attempt}_{DateTime.Now:HHmmss}.jpg");
                    AIDetector.SaveAnnotatedImage(checkPhoto, checkObjects, annotatedPath,
                        $"Попытка центрирования #{attempt}");

                    var checkBoards = checkObjects.Where(o => IsBoardLabel(o.Label)).ToList();

                    if (checkBoards.Count == 0) continue;

                    var checkBoard = checkBoards.OrderByDescending(b => b.Width * b.Height).First();

                    double offsetPxX = checkBoard.CenterX - (cameraWidth / 2.0);
                    double offsetPxY = checkBoard.CenterY - (cameraHeight / 2.0);

                    double offsetMmX = offsetPxX * scaleMmPerPx;
                    double offsetMmY = offsetPxY * scaleMmPerPx;

                    if (invertX) offsetMmX = -offsetMmX;
                    if (invertY) offsetMmY = -offsetMmY;

                    double totalOffsetMm = Math.Sqrt(Math.Pow(offsetMmX, 2) + Math.Pow(offsetMmY, 2));

                    if (totalOffsetMm < 5.0)
                    {
                        Console.WriteLine($"   ✅ УЖЕ В ЦЕНТРЕ! Смещение {totalOffsetMm:F1} мм");
                        centered = true;
                        break;
                    }

                    Console.WriteLine($"   📊 Смещение: dX={offsetMmX:F1}мм, dY={offsetMmY:F1}мм (всего {totalOffsetMm:F1}мм)");

                    boardAbsX += offsetMmX;
                    boardAbsY -= offsetMmY;

                    if (attempt < maxCenteringAttempts) Thread.Sleep(1000);
                }

                Console.WriteLine($"\n🎯 Финальный центр платы: X={boardAbsX:F1}, Y={boardAbsY:F1}");

                Console.WriteLine("\n⏳ Центрирование завершено. Ожидание 2 секунды перед анализом...");
                Thread.Sleep(2000);

                // === ШАГ 3: ФИНАЛЬНЫЕ ФОТО ===
                Console.WriteLine("\n📸 Делаю финальные фото в центре платы...");
                List<string> finalPhotos = new List<string>();
                for (int i = 1; i <= photoCount; i++)
                {
                    Console.WriteLine($"   📸 Финальное фото #{i} из {photoCount}...");
                    string photoPath = camera.CaptureAndSave(targetFolder);
                    if (photoPath != null) finalPhotos.Add(photoPath);
                    if (i < photoCount) Thread.Sleep(1500);
                }

                Console.WriteLine("\n🧠 ИИ анализирует финальные изображения...");
                List<DetectedObject> allObjects = new List<DetectedObject>();

                foreach (var photoPath in finalPhotos)
                {
                    var objects = aiDetector.DetectAll(photoPath, cameraWidth, cameraHeight);
                    allObjects.AddRange(objects);
                    Thread.Sleep(500);
                }

                var finalUnique = RemoveDuplicates(allObjects);
                string finalAnnotatedPath = Path.Combine(annotatedFolder,
                    $"final_analysis_{DateTime.Now:HHmmss}.jpg");
                AIDetector.SaveAnnotatedImage(finalPhotos.Last(), finalUnique, finalAnnotatedPath,
                    "Финальный анализ");

                allObjects = RemoveDuplicates(allObjects);

                var boardsFinal = allObjects.Where(o => IsBoardLabel(o.Label)).ToList();
                var usbs = allObjects.Where(o => IsUsbLabel(o.Label)).ToList();
                var pcbs = allObjects.Where(o => IsPcbLabel(o.Label)).ToList();

                Console.WriteLine($"\n📊 ИИ нашел: {boardsFinal.Count} плат, {usbs.Count} USB, {pcbs.Count} PCB");

                if (boardsFinal.Count == 0) { Console.WriteLine("❌ Плата не найдена."); return; }

                var mainBoard = boardsFinal.OrderByDescending(b => b.Width * b.Height).First();

                double boardMarginPx = 30;
                var usbsOnBoard = usbs.Where(usb =>
                    usb.CenterX >= mainBoard.X - boardMarginPx &&
                    usb.CenterX <= mainBoard.X + mainBoard.Width + boardMarginPx &&
                    usb.CenterY >= mainBoard.Y - boardMarginPx &&
                    usb.CenterY <= mainBoard.Y + mainBoard.Height + boardMarginPx).ToList();

                var pcbsOnBoard = pcbs.Where(pcb =>
                    pcb.CenterX >= mainBoard.X - boardMarginPx &&
                    pcb.CenterX <= mainBoard.X + mainBoard.Width + boardMarginPx &&
                    pcb.CenterY >= mainBoard.Y - boardMarginPx &&
                    pcb.CenterY <= mainBoard.Y + mainBoard.Height + boardMarginPx).ToList();

                if (usbsOnBoard.Count == 0) usbsOnBoard = usbs;
                if (pcbsOnBoard.Count == 0) pcbsOnBoard = pcbs;

                usbsOnBoard = usbsOnBoard.OrderBy(u => u.CenterX).ToList();
                pcbsOnBoard = pcbsOnBoard.OrderBy(p => p.CenterX).ToList();

                if (usbsOnBoard.Count > maxUsbsToProcess)
                    usbsOnBoard = usbsOnBoard.Take(maxUsbsToProcess).ToList();

                if (pcbsOnBoard.Count > maxPcbsToProcess)
                    pcbsOnBoard = pcbsOnBoard.Take(maxPcbsToProcess).ToList();

                Console.WriteLine($"\n🎯 БУДЕМ ОБРАБАТЫВАТЬ: {usbsOnBoard.Count} USB, {pcbsOnBoard.Count} PCB");

                Console.WriteLine("\n⏳ Ожидание 2 секунды перед началом обработки...");
                Thread.Sleep(2000);

                // 🔥 ОБРАБОТКА USB
                if (usbsOnBoard.Count > 0)
                {
                    Console.WriteLine("\n\n🔌 === ОБРАБОТКА USB-ПОРТОВ ===");
                    ProcessTargets(printer, camera, aiDetector, usbsOnBoard, mainBoard, scaleMmPerPx,
                        boardAbsX, boardAbsY, safeZ, minZ, stepZ, processedUsbsFile,
                        cameraWidth, cameraHeight, targetFolder,
                        centeringFolder, approachFolder, finalFolder,
                        maxCenteringIterations, centeringToleranceMm, "usb");
                }

                // 🔥 ОБРАБОТКА PCB
                if (pcbsOnBoard.Count > 0)
                {
                    Console.WriteLine("\n\n🔌 === ОБРАБОТКА PCB (ТРАНСФОРМАТОРОВ) ===");
                    ProcessTargets(printer, camera, aiDetector, pcbsOnBoard, mainBoard, scaleMmPerPx,
                        boardAbsX, boardAbsY, safeZ, minZ, stepZ, processedPcbsFile,
                        cameraWidth, cameraHeight, targetFolder,
                        centeringFolder, approachFolder, finalFolder,
                        maxCenteringIterations, centeringToleranceMm, "pcb");
                }

                Console.WriteLine("\n🏁 ОБРАБОТКА ЗАВЕРШЕНА УСПЕШНО.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n❌ ОШИБКА: {ex.Message}");
                Console.WriteLine($"   Детали: {ex.StackTrace}");
            }

            Console.WriteLine("\n⏳ Ожидание 2 секунды перед выходом...");
            Thread.Sleep(2000);
        }

        static bool IsBoardLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            return label.ToLower().Trim() == "chip";
        }

        static bool IsUsbLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            return label.ToLower().Trim() == "usb";
        }

        static bool IsPcbLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            return label.ToLower().Trim() == "pcb";
        }

        static List<DetectedObject> RemoveDuplicates(List<DetectedObject> objects)
        {
            List<DetectedObject> unique = new List<DetectedObject>();
            foreach (var obj in objects)
            {
                bool isDuplicate = false;
                foreach (var existing in unique)
                {
                    double dist = Math.Sqrt(Math.Pow(obj.CenterX - existing.CenterX, 2) +
                                           Math.Pow(obj.CenterY - existing.CenterY, 2));
                    if (dist < 50.0)
                    {
                        isDuplicate = true;
                        if (obj.Confidence > existing.Confidence)
                        {
                            unique.Remove(existing);
                            unique.Add(obj);
                        }
                        break;
                    }
                }
                if (!isDuplicate) unique.Add(obj);
            }
            return unique;
        }

        static void ProcessTargets(PrinterController printer, CameraCapture camera, AIDetector aiDetector,
            List<DetectedObject> targets, DetectedObject board,
            double scaleMmPerPx, double boardCamX, double boardCamY,
            double safeZ, double minZ, double stepZ,
            string memoryFile, int cameraWidth, int cameraHeight, string targetFolder,
            string centeringFolder, string approachFolder, string finalFolder,
            int maxIterations, double toleranceMm, string targetType)
        {
            List<(double X, double Y)> processedTargets = LoadProcessedTargets(memoryFile);
            Console.WriteLine($"\n💾 Загружено из памяти: {processedTargets.Count} ранее обработанных {targetType.ToUpper()}");
            Console.WriteLine($"🎯 Всего {targetType.ToUpper()} для обработки: {targets.Count}");

            int count = 0;

            foreach (var target in targets)
            {
                double deltaPxX = target.CenterX - board.CenterX;
                double deltaPxY = target.CenterY - board.CenterY;
                double deltaMmX = deltaPxX * scaleMmPerPx;
                double deltaMmY = deltaPxY * scaleMmPerPx;
                if (invertX) deltaMmX = -deltaMmX;
                if (invertY) deltaMmY = -deltaMmY;

                double targetCamX = boardCamX + deltaMmX;
                double targetCamY = boardCamY - deltaMmY;

                bool alreadyProcessed = false;
                foreach (var processed in processedTargets)
                {
                    double dist = Math.Sqrt(Math.Pow(targetCamX - processed.X, 2) + Math.Pow(targetCamY - processed.Y, 2));
                    if (dist < 15.0)
                    {
                        alreadyProcessed = true;
                        Console.WriteLine($"\n   ⏭️ Пропуск {targetType.ToUpper()} #{count + 1} (уже обработан, расстояние {dist:F1}мм)");
                        break;
                    }
                }

                if (alreadyProcessed) continue;

                count++;

                string objectFinalFolder = Path.Combine(finalFolder, $"{targetType}{count}");
                Directory.CreateDirectory(objectFinalFolder);

                Console.WriteLine($"\n   🔌 =============================================");
                Console.WriteLine($"   🔌 === Обработка {targetType.ToUpper()} #{count} из {targets.Count} ===");
                Console.WriteLine($"   🔌 =============================================");
                Console.WriteLine($"   📷 НАЧАЛЬНЫЕ координаты: X={targetCamX:F1}, Y={targetCamY:F1}");
                Console.WriteLine($"   🏷️ Метка: {target.Label} ({target.Confidence:P0})");
                Console.WriteLine($"   📂 Финальная папка: {objectFinalFolder}");

                Console.WriteLine($"\n      🎯 ЦИКЛИЧЕСКОЕ ЦЕНТРИРОВАНИЕ {targetType.ToUpper()}...");

                bool targetCentered = false;
                int iteration = 0;
                double? prevTargetPxX = null;
                double? prevTargetPxY = null;

                double originalTargetCamX = targetCamX;
                double originalTargetCamY = targetCamY;

                while (!targetCentered && iteration < maxIterations)
                {
                    iteration++;
                    Console.WriteLine($"\n      --- Итерация #{iteration} из {maxIterations} ---");

                    MoveCameraTo(printer, targetCamX, targetCamY, safeZ);
                    Thread.Sleep(2000);

                    string centeringPhoto = camera.CaptureAndSave(targetFolder);
                    if (centeringPhoto == null) break;

                    var centeringObjects = aiDetector.DetectAll(centeringPhoto, cameraWidth, cameraHeight);

                    string centeringAnnotated = Path.Combine(centeringFolder,
                        $"{targetType}{count}_iter{iteration}_{DateTime.Now:HHmmss}.jpg");
                    AIDetector.SaveAnnotatedImage(centeringPhoto, centeringObjects, centeringAnnotated,
                        $"{targetType.ToUpper()} #{count} - Итерация #{iteration}");

                    var foundTargets = centeringObjects.Where(o =>
                        (targetType == "usb" && IsUsbLabel(o.Label)) ||
                        (targetType == "pcb" && IsPcbLabel(o.Label))
                    ).ToList();

                    if (foundTargets.Count == 0)
                    {
                        Console.WriteLine($"      ⚠️ {targetType.ToUpper()} не найден! Прерываем.");
                        break;
                    }

                    DetectedObject targetObj;

                    if (prevTargetPxX == null)
                    {
                        targetObj = foundTargets.OrderBy(t =>
                            Math.Sqrt(Math.Pow(t.CenterX - targetCamX, 2) + Math.Pow(t.CenterY - targetCamY, 2))
                        ).First();
                    }
                    else
                    {
                        targetObj = foundTargets.OrderBy(t =>
                            Math.Sqrt(Math.Pow(t.CenterX - prevTargetPxX.Value, 2) + Math.Pow(t.CenterY - prevTargetPxY.Value, 2))
                        ).First();
                    }

                    double distToExpected = Math.Sqrt(
                        Math.Pow(targetObj.CenterX - targetCamX, 2) +
                        Math.Pow(targetObj.CenterY - targetCamY, 2)) * scaleMmPerPx;

                    if (distToExpected > 50.0)
                    {
                        Console.WriteLine($"      ⚠️ Найденный {targetType.ToUpper()} слишком далеко ({distToExpected:F1}мм) — это другой объект!");
                        targetCamX = originalTargetCamX;
                        targetCamY = originalTargetCamY;
                        break;
                    }

                    Console.WriteLine($"      🎯 Целевой: центр=({targetObj.CenterX:F0}, {targetObj.CenterY:F0}), dist={distToExpected:F1}мм");

                    // 🔥 УЧИТЫВАЕМ СМЕЩЕНИЕ КРЕСТИКА
                    double centerX = targetObj.CenterX + crossOffsetPxX;
                    double centerY = targetObj.CenterY + crossOffsetPxY;

                    prevTargetPxX = centerX;
                    prevTargetPxY = centerY;

                    // Считаем смещение от центра кадра с учётом крестика
                    double offsetPxX = centerX - (cameraWidth / 2.0);
                    double offsetPxY = centerY - (cameraHeight / 2.0);

                    // 🔥 ОТЛАДКА: выводим координаты для проверки
                    Console.WriteLine($"      📏 Центр рамки: ({targetObj.CenterX:F0}, {targetObj.CenterY:F0})");
                    Console.WriteLine($"       Крестик: ({centerX:F0}, {centerY:F0})");

                    double offsetMmX = offsetPxX * scaleMmPerPx;
                    double offsetMmY = offsetPxY * scaleMmPerPx;

                    if (invertX) offsetMmX = -offsetMmX;
                    if (invertY) offsetMmY = -offsetMmY;

                    double totalOffsetMm = Math.Sqrt(Math.Pow(offsetMmX, 2) + Math.Pow(offsetMmY, 2));

                    if (totalOffsetMm <= toleranceMm)
                    {
                        Console.WriteLine($"      ✅ В ЦЕНТРЕ! Смещение {totalOffsetMm:F1}мм");
                        targetCentered = true;
                    }
                    else
                    {
                        targetCamX += offsetMmX;
                        targetCamY -= offsetMmY;
                        Console.WriteLine($"      🔄 Корректировка: X={targetCamX:F1}, Y={targetCamY:F1}");
                        Thread.Sleep(500);
                    }
                }

                Console.WriteLine($"\n      📷 ФИНАЛЬНЫЕ координаты: X={targetCamX:F1}, Y={targetCamY:F1}");

                bool finalDuplicate = false;
                foreach (var processed in processedTargets)
                {
                    double dist = Math.Sqrt(Math.Pow(targetCamX - processed.X, 2) + Math.Pow(targetCamY - processed.Y, 2));
                    if (dist < 15.0)
                    {
                        finalDuplicate = true;
                        Console.WriteLine($"\n      ⚠️ ВНИМАНИЕ: после центрирования координаты совпадают с уже обработанным {targetType.ToUpper()}!");
                        break;
                    }
                }

                if (finalDuplicate)
                {
                    count--;
                    continue;
                }

                Console.WriteLine($"\n      🔄 ПРИБЛИЖЕНИЕ...");

                double currentZ = safeZ;
                bool targetIsolated = false;
                int approachSteps = 0;

                while (!targetIsolated && currentZ > minZ && approachSteps < 30)
                {
                    currentZ -= stepZ;
                    if (currentZ < minZ) currentZ = minZ;
                    approachSteps++;

                    Console.WriteLine($"\n      ⬇️ Z={currentZ:F0} мм...");
                    MoveCameraTo(printer, targetCamX, targetCamY, currentZ, feedrate: 800);
                    Thread.Sleep(1500);

                    string stepPhoto = camera.CaptureAndSave(targetFolder);
                    if (stepPhoto != null)
                    {
                        var stepObjects = aiDetector.DetectAll(stepPhoto, cameraWidth, cameraHeight);

                        int targetCount = stepObjects.Count(o =>
                            (targetType == "usb" && IsUsbLabel(o.Label)) ||
                            (targetType == "pcb" && IsPcbLabel(o.Label))
                        );
                        Console.WriteLine($"      🔍 В кадре {targetType.ToUpper()}: {targetCount}");

                        string approachAnnotated = Path.Combine(approachFolder,
                            $"{targetType}{count}_z{currentZ:F0}_{DateTime.Now:HHmmss}.jpg");
                        AIDetector.SaveAnnotatedImage(stepPhoto, stepObjects, approachAnnotated,
                            $"{targetType.ToUpper()} #{count} - Z={currentZ:F0} ({targetCount} шт)");

                        if (targetCount == 1)
                        {
                            Console.WriteLine($"      ✅ 1 {targetType.ToUpper()} в кадре! Z={currentZ:F0}");

                            string finalAnnotated = Path.Combine(objectFinalFolder,
                                $"{targetType}{count}_final_{DateTime.Now:HHmmss}.jpg");
                            AIDetector.SaveAnnotatedImage(stepPhoto, stepObjects, finalAnnotated,
                                $"✅ {targetType.ToUpper()} #{count} - ФИНАЛЬНОЕ ФОТО");

                            targetIsolated = true;
                        }
                        else if (targetCount == 0)
                        {
                            Console.WriteLine($"      ⚠️ Исчез! Откат...");
                            currentZ += stepZ;
                            MoveCameraTo(printer, targetCamX, targetCamY, currentZ, feedrate: 800);
                            Thread.Sleep(1000);
                            targetIsolated = true;
                        }
                    }
                }

                Console.WriteLine($"\n      ⏸️ ПАУЗА на Z={currentZ:F0}...");
                Thread.Sleep(2000);

                Console.WriteLine($"      ⬆️ ОТДАЛЯЕМСЯ до Z={safeZ}...");
                MoveCameraTo(printer, targetCamX, targetCamY, safeZ, feedrate: 1500);
                Thread.Sleep(2000);

                // 🔥 ИСПРАВЛЕНО: ToUpper() вместо UPPER()
                Console.WriteLine($"      ✅ {targetType.ToUpper()} #{count} обработан!");

                SaveProcessedTarget(memoryFile, targetCamX, targetCamY);
                processedTargets.Add((targetCamX, targetCamY));

                Console.WriteLine($"      💾 Сохранено в память: X={targetCamX:F1}, Y={targetCamY:F1}");
                Console.WriteLine($"      📂 Финальное фото в: {objectFinalFolder}");

                if (count < targets.Count)
                {
                    Console.WriteLine($"\n⏳ Ожидание 2 секунды перед следующим {targetType.ToUpper()}...");
                    Thread.Sleep(2000);
                }
                else
                {
                    Thread.Sleep(3000);
                }
            }
            Console.WriteLine($"\n🎉 Все {count} {targetType.ToUpper()} обработаны!");
        }

        static List<(double X, double Y)> LoadProcessedTargets(string filePath)
        {
            List<(double X, double Y)> result = new List<(double X, double Y)>();

            if (!File.Exists(filePath)) return result;

            try
            {
                string[] lines = File.ReadAllLines(filePath);
                foreach (string line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] parts = line.Split(',');
                    if (parts.Length == 2 &&
                        double.TryParse(parts[0], out double x) &&
                        double.TryParse(parts[1], out double y))
                    {
                        result.Add((x, y));
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ⚠️ Ошибка чтения: {ex.Message}");
            }
            return result;
        }

        static void SaveProcessedTarget(string filePath, double x, double y)
        {
            try
            {
                using (StreamWriter writer = File.AppendText(filePath))
                {
                    writer.WriteLine($"{x:F2},{y:F2}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ⚠️ Ошибка сохранения: {ex.Message}");
            }
        }

        static void MoveCameraTo(PrinterController printer, double targetCamX, double targetCamY, double z, int feedrate = 3000)
        {
            double nozzleX = targetCamX - camOffsetX;
            double nozzleY = targetCamY - camOffsetY;

            nozzleX = Math.Max(0, Math.Min(350, nozzleX));
            nozzleY = Math.Max(0, Math.Min(350, nozzleY));

            printer.MoveTo(nozzleX, nozzleY, z, feedrate);
        }
    }

    public class TargetInfo
    {
        public double CenterPxX { get; set; }
        public double CenterPxY { get; set; }
        public double WidthPx { get; set; }
    }
}
