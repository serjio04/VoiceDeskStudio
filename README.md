<div align="center">
  <img src="Assets/voicedesk-256.png" width="96" alt="VoiceDesk Studio" />
  <h1>VoiceDesk Studio</h1>
  <p>Локальная голосовая студия для Windows</p>
  <p><b>Версия 1.1</b> · Windows x64 · .NET 8</p>
</div>


<div align="center">
  <a href="https://github.com/serjio04/VoiceDeskStudio/releases/download/v1.1/VoiceDeskStudio-Setup-1.1.0-x64.exe">
    <img src="https://img.shields.io/badge/Скачать-VoiceDesk_Studio_1.1-2563EB?style=for-the-badge&logo=windows&logoColor=white" alt="Скачать установщик VoiceDesk Studio 1.1" />
  </a>
  <p>Установщик Windows x64 · .NET 8 включён</p>
</div>
## Возможности

- Запись диктовок и локальное распознавание речи.
- Плавающая панель и управление из системного трея.
- История сессий, воспроизведение записей и текстовый редактор.
- Словарь замен, статистика и экспорт TXT, JSON, WAV и ZIP.
- Уведомление при копировании текста.
- Горячие клавиши и системное оформление окна Windows.

## Установка

Откройте [страницу релиза 1.1](https://github.com/serjio04/VoiceDeskStudio/releases/tag/v1.1) и скачайте установщик и запустите его.

Для сборки с .NET Runtime в составе отдельная установка .NET не требуется. Для записи нужен микрофон и разрешение Windows на доступ к нему.

## Управление

| Действие | Клавиши |
| --- | --- |
| Начать запись / пауза / продолжить | Ctrl + Shift + Space |
| Завершить запись | Ctrl + Shift + Enter |
| Показать / скрыть плавающую панель | Ctrl + Shift + F9 |
| Полноэкранный режим | F11 |
| Выход из полноэкранного режима | Esc |

В плавающей панели снимите или установите галочку «Поверх других окон». Перетащите панель за заголовок в нужное место. Положение и режим сохраняются.

## Конфиденциальность

Записи и тексты хранятся локально в `%LOCALAPPDATA%\VoiceDesk\Studio`. Распознавание выполняется на устройстве с использованием моделей ONNX.

## Сборка из исходников

Установите .NET 8 SDK и выполните

```powershell
dotnet restore
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Модели из папки `Models` должны находиться рядом с приложением в опубликованной сборке. Для создания установщика доступен скрипт `installer/build-installer.ps1` и требуется Inno Setup.

## Лицензии

См. [LICENSE.txt](LICENSE.txt) и [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
