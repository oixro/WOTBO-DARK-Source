# DPI и масштабирование

## Проблема

При масштабировании Windows 125/150 % окно WOTBO выглядело мыльным:
процесс был DPI-unaware, поэтому Windows растягивала готовый растровый
кадр, а не перерисовывала интерфейс в физических пикселях.

## Решение

В `app.manifest` включён DPI awareness:

```xml
<application xmlns="urn:schemas-microsoft-com:asm.v3">
  <windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true</dpiAware>
    <longPathAware xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">true</longPathAware>
  </windowsSettings>
</application>
```

В `App.config` включено автоматическое масштабирование WinForms:

```xml
<appSettings>
  <add key="EnableWindowsFormsHighDpiAutoResizing" value="true"/>
</appSettings>
```

Дизайнерские контролы масштабируются через `AutoScaleMode.Dpi`
(`AutoScaleDimensions = 96x96`). Координаты и размер окна, которые
задаются в коде, пересчитываются через `WOTBO.UI.Dpi`:

```csharp
Location = Dpi.Scale(this, 20, 85);
Size = Dpi.ScaleSize(this, 15, 15);
```

`Dpi.Factor` считает масштаб по ширине `PanelMain / 395` (с fallback на
`Control.DeviceDpi / 96`). Это надёжнее: на некоторых системах
`DeviceDpi` возвращает 96 даже при масштабе 125–200 %, а WinForms при этом
уже масштабирует контролы. Используется в:

- размере окна: `ApplyWindowSize()` берёт фактические границы `PanelMain`;
- `PanelNavigator` — `405 → 105`, верх `36`;
- дополнительных элементах вкладки «Интерфейс»;
- расположении `DirectPlay` без NVIDIA;
- кнопках навигации `195,284`.

Размер окна задаётся в `Load` и по `DpiChanged`, после автоскейла WinForms:
`ClientSize = (PanelMain.Right, PanelMain.Bottom)`. Это исключает обрезку
правой колонки, потому что `PanelMain` шире базовых `390×305`.

## Пользовательский масштаб интерфейса

В настройках WOTBO есть выбор масштаба всего интерфейса: `100 %`, `110 %`,
`125 %`, `150 %` (`HKCU\Software\oixro\wotbo\uiScale`). Это множитель к
системному масштабу Windows, а не абсолютный масштаб. Настройки показывают
формулу и итог: например, при Windows 175 % кнопки подписаны `175 %`,
`193 %`, `219 %`, `263 %`, а подпись гласит «Windows 175 % × 100 % = 175 %».
Итог (`Dpi.EffectiveScale = SystemScale × UserScale`) применяется при
следующем запуске:

- главное окно после `InitializeComponent` масштабируется через
  `Control.Scale`, затем `Dpi.ScaleFonts` умножает размеры шрифтов
  (наследуемые шрифты не трогаются, чтобы не увеличить их дважды);
- `Dpi.UserScale` учитывается в `Dpi.Px`/`Dpi.ScreenFactor`, поэтому
  динамические контролы и окна, созданные в коде, получают тот же масштаб;
- окна с ручной раскладкой создают шрифты через `Dpi.CreateFont` и размеры
  через `Dpi.Px`;
- EULA масштабируется так же, как главное окно;
- `Dpi.SystemScale`/`Dpi.SystemScalePercent` возвращают масштаб Windows
  (через `Graphics.FromHwnd(IntPtr.Zero)`), чтобы настройки показывали
  реальный итог, а `Dpi.UserScale` хранит выбранный множитель.

Стандартная высота главного окна — `550` px в единицах 96 DPI
(`DefaultWindowHeight`). Минимальная высота равна фиксированной ширине окна
(около `395` px в единицах 96 DPI), поэтому при минимальном размере окно
квадратное. Сохранённая пользователем высота делится на `Dpi.Factor`
(системный DPI × пользовательский масштаб), поэтому при выбранном масштабе
интерфейса окно не растёт от запуска к запуску.

## Ограничения

- Масштаб, изменённый **во время работы** приложения, применяется после
  перезапуска WOTBO. Это поведение DPI-aware WinForms-приложения.
- При переносе окна на монитор с другим масштабом WinForms пересчитывает
  контролы; координаты `PanelNavigator` берутся из `DeviceDpi` в момент
  перехода.
- `NavigationController` поднимает активную панель и панель страниц наверх;
  `PanelNavigator` отменяет устаревшие анимации, если пользователь быстро
  переключает категории или страницы 1–2.
- Проверено на 100 % и 200 %: при 200 % окно становится `790×612`,
  интерфейс полностью помещается и остаётся чётким.
- На 125/150 % действует та же формула `390×factor` / `305×factor`.
