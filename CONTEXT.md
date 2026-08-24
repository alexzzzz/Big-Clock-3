# CONTEXT — Big Clock

## Glossary

- **Big Clock (Часы)** — Android-приложение, один экран, полноэкранные цифровые часы ЧЧ:ММ с мигающим `:`.
- **Display (Отображение)** — строка ЧЧ:ММ, где ЧЧ и ММ — двузначные, `:` — отдельный overlay-элемент, мигает 500 мс вкл / 500 мс выкл, синхронизировано к системной секунде, занимает половину обычной ширины.
- **Fullscreen (Полный экран)** — immersive режим, системные status/nav панели скрыты, `keepScreenOn=true`, принудительный `sensorLandscape`, `ShortEdges`; чёрный фон остаётся под вырезом, цифры не заходят за вырез — safe-отступы из insets (`SystemBars` ∪ `DisplayCutout`).
- **Tick (Тик)** — обновление дисплея: ЧЧ:ММ — раз в минуту, `:` — раз в 500 мс, выравнивание к началу секунды через `Handler.postAtTime`.
- **Font (Шрифт)** — `digital-7 (mono).ttf` (`Resources/font/digital_7_mono.ttf`), моноширинный семисегментный, подключён как `@font/digital_7_mono`.
- **Compressed Space (Сжатый пробел)** — пробел между ЧЧ и ММ в `clockText`, сжатый `ScaleXSpan(0.5)` до 50% ширины, обеспечивает узкий зазор для оверлея двоеточия.
- **Colon Overlay (Оверлей двоеточия)** — отдельный `TextView` `colonText`, наложенный по центру поверх `clockText` (`bias 0.5`), мигает через `Alpha` без влияния на компоновку, визуально занимает 50% ширины благодаря узкому зазору.
- **Maximize (Максимизация)** — ручной подбор размера шрифта по `TextPaint` (`88 88` с 50% пробелом) бинарным поиском до заполнения `1.0×1.0` контейнера, без `autoSize`.
- **HSL Gesture (HSL-жест)** — одномерный drag одним пальцем по экрану: горизонталь управляет тоном `H`, вертикаль — светлотой `L`, фон остаётся чёрным. `_Avoid_: свайп, swipe, fling`.
- **Hue (Тон, H)** — тон 0–360° по HSL, `S=100%` фиксировано; непрерывный drag: `H = (H0 + dx/width×360) mod 360`, одна ширина экрана = полный круг. `_Avoid_: цветовой тон, оттенок`.
- **Lightness (Светлота, L)** — светлота текста 10–100% по HSL, `S=100%`; вверх — ярче, `L=100%` — белый независимо от `H`. `_Avoid_: яркость экрана, brightness`.
- **Saturation (Насыщенность, S)** — фиксирована `100%` для сохранения смысла `H`; не управляется жестом. `_Avoid_: интенсивность`.
- **Axis Lock (Фиксация оси)** — после превышения `touchSlop ≈8dp` жест лочится на доминирующую ось (`|dx|>|dy|` → H, иначе L) до `ACTION_UP`. `_Avoid_: snap, lock direction`.
- **Dead Zone (Мёртвая зона)** — полоса 24dp от каждого края экрана, где старт жеста игнорируется и отдаётся системе для `TransientBarsBySwipe`. `_Avoid_: edge exclusion`.

## Context Map

Single-context — один bounded context (отображение времени), без доменных sub-модулей.

## Build

- **TargetFramework** — `net11.0-android` (`Microsoft.NET.Sdk`), `SupportedOSPlatformVersion 26`, `ApplicationId com.alexzzzz.bigclock` (`BigClock.csproj:4`).
- **Solution** — `BigClock3.sln` (Visual Studio 17, Debug/Release AnyCPU).
- **Toolchain** — .NET 11 preview + workload `android` 37.0, JDK 21 LTS (`Android/jdk`), Android SDK 37 (`build-tools 36.0.0`), сборка `dotnet build -c Release`.
