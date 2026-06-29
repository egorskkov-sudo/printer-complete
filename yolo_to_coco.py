import os
import json
import glob
from PIL import Image

# === НАСТРОЙКИ ПУТЕЙ ===
# Путь к папке с вашими данными
DATA_DIR = r"C:\Users\User\Desktop\ConsoleApp1\data"
# Путь к файлу с классами
CLASSES_FILE = os.path.join(DATA_DIR, "classes.txt")
# Имя выходного файла в формате COCO
OUTPUT_JSON = os.path.join(DATA_DIR, "annotations_coco.json")

def yolo_to_coco():
    # 1. Читаем названия классов
    if not os.path.exists(CLASSES_FILE):
        print(f"Ошибка: Файл {CLASSES_FILE} не найден!")
        return
        
    with open(CLASSES_FILE, 'r', encoding='utf-8') as f:
        classes = [line.strip() for line in f if line.strip()]
    
    print(f"Загружено классов: {len(classes)} -> {classes}")

    # 2. Инициализируем структуру COCO JSON
    coco_data = {
        "info": {
            "description": "Converted from YOLO format",
            "version": "1.0",
            "year": 2026
        },
        "licenses": [],
        "categories": [],
        "images": [],
        "annotations": []
    }

    # Заполняем категории (в COCO ID обычно начинаются с 1)
    for idx, class_name in enumerate(classes):
        coco_data["categories"].append({
            "id": idx + 1,
            "name": class_name,
            "supercategory": "none"
        })

    # 3. Находим все изображения
    image_paths = glob.glob(os.path.join(DATA_DIR, "*.jpg"))
    # Также можно добавить *.jpeg или *.png, если они есть
    # image_paths += glob.glob(os.path.join(DATA_DIR, "*.png")) 
    
    if not image_paths:
        print("Изображения (.jpg) не найдены в папке!")
        return

    image_id_counter = 1
    annotation_id_counter = 1

    print(f"Найдено изображений: {len(image_paths)}. Начинаю конвертацию...")

    # 4. Обрабатываем каждое изображение
    for img_path in image_paths:
        img_name = os.path.basename(img_path)
        txt_path = img_path.replace('.jpg', '.txt').replace('.jpeg', '.txt').replace('.png', '.txt')

        # Получаем реальные размеры изображения
        try:
            with Image.open(img_path) as img:
                img_width, img_height = img.size
        except Exception as e:
            print(f"Не удалось открыть изображение {img_name}: {e}")
            continue

        # Добавляем информацию об изображении
        coco_data["images"].append({
            "id": image_id_counter,
            "file_name": img_name,
            "width": img_width,
            "height": img_height
        })

        # Если для картинки есть файл разметки
        if os.path.exists(txt_path):
            with open(txt_path, 'r', encoding='utf-8') as f:
                for line in f:
                    parts = line.strip().split()
                    if len(parts) != 5:
                        continue # Пропускаем некорректные строки
                    
                    # Парсим YOLO формат: <class_id> <x_center> <y_center> <width> <height>
                    yolo_class_id = int(parts[0])
                    x_center, y_center, w_norm, h_norm = map(float, parts[1:])

                    # Переводим в абсолютные пиксели для COCO
                    # COCO требует формат: [x_min, y_min, width, height]
                    abs_w = w_norm * img_width
                    abs_h = h_norm * img_height
                    x_min = (x_center - w_norm / 2.0) * img_width
                    y_min = (y_center - h_norm / 2.0) * img_height

                    # Защита от выхода за границы изображения (округление может дать минус)
                    x_min = max(0.0, x_min)
                    y_min = max(0.0, y_min)
                    
                    # Ограничиваем ширину и высоту, чтобы они не вылезали за края
                    if x_min + abs_w > img_width:
                        abs_w = img_width - x_min
                    if y_min + abs_h > img_height:
                        abs_h = img_height - y_min

                    # Добавляем аннотацию
                    coco_data["annotations"].append({
                        "id": annotation_id_counter,
                        "image_id": image_id_counter,
                        "category_id": yolo_class_id + 1, # +1, так как в COCO классы с 1
                        "bbox": [round(x_min, 2), round(y_min, 2), round(abs_w, 2), round(abs_h, 2)],
                        "area": round(abs_w * abs_h, 2),
                        "iscrowd": 0
                    })
                    annotation_id_counter += 1

        image_id_counter += 1

    # 5. Сохраняем результат в JSON
    with open(OUTPUT_JSON, 'w', encoding='utf-8') as f:
        json.dump(coco_data, f, indent=4, ensure_ascii=False)

    print(f"\n✅ Конвертация успешно завершена!")
    print(f"Всего изображений: {len(coco_data['images'])}")
    print(f"Всего аннотаций (bbox): {len(coco_data['annotations'])}")
    print(f"Файл сохранен: {OUTPUT_JSON}")

if __name__ == "__main__":
    yolo_to_coco()