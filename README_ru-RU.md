<p align="center"><a href="README.md">English</a> · <a href="README_zh-cn.md">简体中文</a> · <a href="README_zh-tw.md">繁體中文</a> · <strong>Русский</strong></p>

<h1 align="center">
  <img src="Doc/Home/Banner.webp" alt="Grasscutter Tools" width="100%">
</h1>

<p align="center"><strong>Открытый набор GM-инструментов для одной аниме-игры</strong></p>

<p align="center">
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/jie65535/GrasscutterCommandGenerator/total?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/jie65535/GrasscutterCommandGenerator/build.yml?branch=main&amp;style=flat-square"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <img alt="Windows" src="https://img.shields.io/badge/platform-Windows-366ea6?style=flat-square">
</p>

<p align="center">
  <strong><a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest">Скачать</a></strong> · <a href="https://gitee.com/jie65535/GrasscutterCommandGenerator/releases">Gitee</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases">Версии</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/issues">Ошибки</a>
</p>

GcTools (Grasscutter Tools) — приложение для Windows, которое позволяет выполнять действия на сервере без ручного ввода команд. Составлять команды и редактировать файлы сервера можно и без подключения.

![Главная страница GcTools с поиском, избранными действиями и редакторами данных](Doc/Home/ru-RU.webp)

## Возможности

- **Удалённые команды.** Войдите по коду из игры или с помощью токена консоли. Выполняйте действия по одному или ставьте их в очередь и просматривайте ответы сервера.
- **Персонажи и предметы.** Выдавайте героев, оружие и материалы. Настраивайте уровни, созвездия, таланты и свойства артефактов или выбирайте готовые сборки.
- **Игрок и мир.** Меняйте параметры игрока и уровень мира, открывайте игровые функции, создавайте монстров и объекты. Телепортируйтесь по координатам или ориентирам, меняйте погоду и время.
- **Задания и достижения.** Находите, принимайте и завершайте задания. Выдавайте и отзывайте достижения группами, меняйте прогресс.
- **Управление сервером.** Создавайте аккаунты, настраивайте права и блокировки, отправляйте письма с вложениями одному игроку или всему серверу.
- **Автоматизация.** Сохраняйте свои команды, назначайте горячие клавиши и задавайте интервал и число повторов.
- **Редакторы.** Ищите игровые тексты на разных языках, редактируйте баннеры, магазины, добычу и события. Загрузите сохранённые файлы на сервер, чтобы применить изменения.

## Интерфейс

<table>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Characters.webp"><img src="Doc/Home/Characters.webp" alt="Персонажи" width="100%"></a><br>Персонажи</td>
    <td width="50%" align="center"><a href="Doc/Home/Loadouts.webp"><img src="Doc/Home/Loadouts.webp" alt="Сборки героев" width="100%"></a><br>Сборки героев</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Artifacts.webp"><img src="Doc/Home/Artifacts.webp" alt="Артефакты" width="100%"></a><br>Артефакты</td>
    <td width="50%" align="center"><a href="Doc/Home/Landmarks.webp"><img src="Doc/Home/Landmarks.webp" alt="Ориентиры" width="100%"></a><br>Ориентиры</td>
  </tr>
</table>

## Поддерживаемые серверы

| Сервер | Что нужно для подключения |
| --- | --- |
| Grasscutter | Вход через OpenCommand по коду из игры или токену консоли. |
| LunaGC / LunaGC-Renewed | Выберите «LunaGC / LunaGC-Renewed» и подключитесь через OpenCommand. Доступные команды зависят от сборки. |
| AstaPS | Используйте OpenCommand 1.8.0. При отсутствии автоопределения выберите AstaPS вручную. Локальный адрес по умолчанию `http://127.0.0.1:8088`. |
| Open-Shen (экспериментальная поддержка) | Адрес службы управления gRPC, токен и UID игрока. Доступна часть функций. |

**Сервер на этом ПК.** В новом интерфейсе откройте «Подключение» → «Подключить локальный сервер». Выберите или перетащите папку с `config.json` или `open-shen.toml`. Если нужны изменения, остановите сервер перед подтверждением. Запустите его снова, дождитесь обнаружения и подключитесь.

- Для Grasscutter, LunaGC и AstaPS можно установить встроенный [OpenCommand 1.8.0](https://github.com/jie65535/gc-opencommand-plugin/releases/latest). Если настроек плагина нет, GcTools создаст их со случайным токеном. Существующие настройки сохранятся. Перед обновлением создаётся резервная копия плагина.
- Для сборки Open-Shen «всё в одном» можно сохранить копию настроек и включить локальное управление. Новый токен даёт все права администратора. Для подключения укажите игровой UID. Для нового игрового аккаунта нужно не менее 3 символов в имени и 8 в пароле.

Не делитесь файлами с токенами. Для удалённых серверов и нестандартных настроек доступно ручное подключение.

Подключитесь к Open-Shen и откройте «Редактор баннеров» на главной странице. При локальном подключении программа ищет пакет ресурсов автоматически. Можно выбрать пакет своего региона вручную. Выберите баннер персонажей или оружия, при желании измените состав и время окончания, затем нажмите «Открыть сейчас». Чтобы изменить или закрыть баннер, выберите запись в разделе «История на этом ПК». Изменения касаются всего региона. Сервер не возвращает список расписаний, поэтому проверяйте доступность в игре.

Кнопка «Восстановить отряд» лечит отряд и пополняет энергию, если сервер это поддерживает. В Grasscutter появятся сферы энергии. В дополнительных действиях AstaPS есть тест DPS. Он восстанавливает отряд и запускает общее испытание на сцене. Результат смотрите в игре.

Чтобы повторить бой, включите восстановление отряда перед созданием противников. Щёлкните правой кнопкой мыши по кнопке «Создать ещё раз», чтобы назначить сочетание клавиш для этих параметров. При смене аккаунта временные записи удаляются.

В новом интерфейсе «Путешествия» объединяют сцены и ориентиры. Выберите ориентир, чтобы переместиться к нему, изменить координаты или добавить закладку. На вкладках «Сцены», «Подземелья» и «Катсцена» доступны полные списки. Ориентир входа переносит к дверям. Чтобы войти сразу, выберите подземелье на вкладке «Подземелья».

Нажмите `Ctrl+V` в строке поиска ориентиров или в любом поле координат, чтобы вставить `1234 265 -981 3` или `/tp pos 1234 265 -981 3`. Последнее число задаёт необязательный ID сцены. Вставка и одиночный щелчок по недавнему месту открывают предварительный просмотр. Проверьте координаты перед перемещением. Щёлкните правой кнопкой мыши по кнопке «Копировать координаты», чтобы скопировать команду перемещения.

Перед пропуском шага AstaPS проверяет прогресс задания. Считайте текущую позицию перед перемещением, чтобы вернуться к ней в этом сеансе. Координаты округляются до целых. Для постоянного хранения сохраните закладку. При автоматическом определении AstaPS можно посмотреть итог одиночной поддерживаемой очистки инвентаря до подтверждения. Если ответ не пришёл, проверьте результат в игре перед повтором.

## Быстрый старт

Для запуска нужны Windows и .NET Framework 4.8. Скачайте и запустите файл `.exe`. В версии 2.0 по умолчанию открывается новый интерфейс. Чтобы вернуться к прежнему, нажмите «Классика» в левом нижнем углу.

**Вход по коду из игры**

1. Войдите в игру и дождитесь загрузки мира.
2. Откройте «Подключение», выберите тип сервера и укажите адрес OpenCommand. Нажмите «Проверить адрес».
3. Выберите «Код из игры», введите свой UID и нажмите «Получить код». Введите четыре цифры из сообщения в игре.
4. Нажмите **Ctrl + K** и найдите «Цветок-сахарок». Укажите количество 1 и нажмите «Выдать предмет». Если действие ожидает запуска, нажмите **F5**. Проверьте инвентарь в игре.

## Частые вопросы

<details>
<summary>Что делать, если адрес не проходит проверку?</summary>

Если сервер работает на вашем компьютере, убедитесь, что он запущен и плагин OpenCommand загружен. Попробуйте адрес по умолчанию. Если вы играете на чужом сервере, уточните у администратора адрес и порт OpenCommand. Они могут отличаться от тех, что вы используете для входа в игру.

</details>

<details>
<summary>Почему после входа не хватает прав?</summary>

Код подтверждает, что вы вошли в свой игровой аккаунт. Доступ к действиям определяет сервер. На своём сервере откройте подсказку «Как выдать права», когда она появится. На чужом сервере обратитесь к администратору.

</details>

## Разработка и участие в проекте

<details>
<summary>Сборка и тестирование в Windows</summary>

Установите Visual Studio 2022 и пакет разработчика .NET Framework 4.8. Откройте командную строку разработчика в корне репозитория и выполните следующие команды.

```bat
msbuild Source/GrasscutterTools.sln /restore /t:Build /p:Configuration=Release
msbuild Source/Tests/ReleaseResources.proj
msbuild Source/Tests/Workbench.proj /p:Configuration=Release
```

Для обновления игровых данных запустите [утилиту](Tools/README.md) из корня репозитория. Просмотрите изменения и добавьте `--write` для записи. Проверьте [Resources](Source/GrasscutterTools/Resources) и пересоберите проект.

[Автоматические сборки](https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml)

</details>

Сообщайте об ошибках и предлагайте улучшения в [Issues](https://github.com/jie65535/GrasscutterCommandGenerator/issues). Укажите тип сервера, версию плагина и шаги для воспроизведения ошибки. Скройте токены, коды подтверждения и частные адреса. Исправления и переводы можно прислать через [Pull Request](https://github.com/jie65535/GrasscutterCommandGenerator/pulls).

## Благодарности

Русский перевод — [Юрий Дворецкий](https://github.com/yurikenjx), с исправлениями от [EgorBron](https://github.com/EgorBron).

[Grasscutter](https://github.com/Grasscutters/Grasscutter) · [LunaGC-Renewed](https://github.com/Merprose2/LunaGC-Renewed) · [Open-Shen](https://github.com/KingRainbow44/Open-Shen) · [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin) · [CharacterBuilder](https://github.com/Penelopeep/CharacterBuilder) · [CharacterBuilderUpdate](https://github.com/kaedari1/CharacterBuilderUpdate) · [BetterGI](https://github.com/babalae/better-genshin-impact) · [genshin-db](https://github.com/theBowja/genshin-db) · [DeepSeek](https://www.deepseek.com/) · [OpenAI Codex (Astra)](https://openai.com/codex/)

## Лицензия

Проект распространяется на условиях [GNU Affero General Public License v3.0](LICENSE).
