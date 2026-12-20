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

## Быстрый старт

Скачайте файл `.exe` из выпуска и запустите его в Windows с .NET Framework 4.8.

- **Локальный сервер.** Нажмите «Подключить локальный сервер» и выберите или перетащите папку сервера. Перед установкой плагина или изменением настроек остановите сервер. Затем запустите его и подключитесь.
- **Удалённый сервер.** Grasscutter, LunaGC и AstaPS используют [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin). Войдите в игру, укажите в GcTools адрес плагина и свой UID, затем введите четырёхзначный код из игры.
- **Open-Shen (экспериментальная поддержка).** Укажите адрес службы управления gRPC, токен и UID игрока. Доступна часть действий. Храните токен в тайне.

Нажмите **Ctrl + K**, чтобы найти предмет, персонажа или действие. Проверьте получателя и нажмите **F5** для выполнения подготовленной команды.

## Возможности

- **Персонажи и предметы.** Настраивайте персонажей и экипировку, выдавайте оружие и материалы, редактируйте артефакты.
- **Мир и задания.** Телепортируйтесь, создавайте монстров, меняйте погоду, управляйте заданиями и достижениями.
- **Сервер.** Управляйте аккаунтами и правами, отправляйте почту, редактируйте баннеры, магазины, добычу и события.
- **Команды.** Проверяйте и запускайте команды группами, назначайте горячие клавиши и настраивайте расписание.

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
