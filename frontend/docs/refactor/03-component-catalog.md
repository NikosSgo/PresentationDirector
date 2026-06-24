# Каталог компонентов

> Таксономия из трёх уровней. Зависимости текут вниз: доменные → составные →
> примитивы. Примитив не знает про stores/services; доменный может.

## Уровни

1. **Примитивы (`components/ui/`)** — без бизнес-логики, управляются только props/slots/emits.
   Из них собирается всё. Тёмная/светлая темы — только через токены.
2. **Составные (`components/composite/`, новая папка)** — комбинации примитивов без
   привязки к домену (напр. `Field` = label + control + hint + error; `Toolbar`).
3. **Доменные (`components/<domain>/`)** — `editor/`, `assistant/`, `execution/`,
   `plugins/`. Знают про stores/типы. Получают данные, эмитят намерения.

## 1. Примитивы — что есть

| Компонент | Статус | Заметки |
|---|---|---|
| `AppButton` | ✅ | variants primary/secondary/ghost/danger; добавить `icon`-слот left/right, `block` |
| `AppInput` | ✅ | свести с будущим `Field` |
| `AppCard` | ✅ | variants; перевести тени на `--shadow-*` |
| `AppModal` | ✅ | проверить фокус-ловушку/`Esc`/возврат фокуса |
| `AppTabs` | ✅ | переиспользовать для правого дока и инспектора |
| `AppBadge` | ✅ | статусные варианты под токены |
| `AppSpinner` | ✅ | |
| `AppEmptyState` | ✅ | применить во всех доках |
| `AppErrorBoundary` | ✅ | обернуть тяжёлые панели |
| `AppKbd` | ✅ | |

## 2. Примитивы — добавить (приоритет сверху вниз)

| Компонент | Статус | Зачем | База |
|---|---|---|---|
| **`AppIconButton`** | ✅ готов, применён в топбаре редактора | Сейчас ~10+ копий `<button class="w-8 h-8 flex … rounded-lg border …">` | свой (обёртка над button) |
| **`AppSegmentedControl`** | ✅ готов, применён (mode-toggle edit/ai) | mode-toggle и workspace-пресеты вручную | свой (role=radiogroup, стрелки) |
| **`AppTooltip`** | ✅ готов (применить по месту) | Доступный тултип | reka-ui Tooltip |
| **`AppSwitch`** | ✅ готов (применить по месту) | Тогглы (ripple mode, snapping) | reka-ui Switch |
| **`AppSlider`** | ✅ готов (применить по месту) | Volume/opacity/scale/feather/intensity | reka-ui Slider |
| **`AppPopover`** | ⏳ Фаза 3 (при появлении потребителя) | Keyframe value editor, пикеры, меню «+» | reka-ui Popover |
| **`AppSelect`** / **`AppDropdownMenu`** | ⏳ Фаза 3 | Списки/меню (переход type, easing, проект) | reka-ui Select/DropdownMenu |
| **`AppNumberField`** | ⏳ Фаза 3 | Числовой ввод с шагами/клампом | reka-ui NumberField |
| **`AppColorField`** | ⏳ Фаза 3 | Цвет субтитров/текста | свой (input color + hex) |
| **`AppScrollArea`** | ⏳ Фаза 3 | Единые скроллбары в доках | reka-ui ScrollArea |
| **`AppContextMenu`** | ⏳ Фаза 3 | ПКМ на клипах/треках/ассетах | reka-ui ContextMenu |
| **`AppResizablePanels` / `AppSplitter`** | ⏳ Фаза 3 (ядро IA) | Ресайз доков (см. `02`) | reka-ui Splitter |
| **`AppDrawer` / `AppSheet`** | ⏳ Фаза 3 (адаптив) | Media/Inspector на узких экранах | reka-ui Dialog (side) |

> Оставшиеся (⏳) строятся в Фазе 3 вместе со своим первым потребителем, чтобы не
> плодить неиспользуемый код. Базовый набор (IconButton, SegmentedControl, Tooltip,
> Switch, Slider) готов и достаточен, чтобы начать перестройку IA.

> `reka-ui` уже в зависимостях — используем его примитивы для доступности/поведения,
> а наши `App*` дают единый стиль через токены.

## 3. Составные — выделить

| Компонент | Из чего | Где нужен |
|---|---|---|
| **`Field`** | label + control-slot + hint + error (+ vee-validate) | все формы/инспектор/модалки |
| **`FormRow` / `PropertyRow`** | подпись слева + контрол справа, компактно | инспектор (Transform/Speed/Volume) |
| **`Toolbar`** | контейнер для группы `IconButton` с разделителями | топбар, шапки панелей, таймлайн |
| **`PanelHeader`** | заголовок панели + действия + collapse | каждый док |
| **`Dock`** | обёртка региона: header + scrollarea + resize-handle + collapse | left/right/bottom доки |
| **`SectionAccordion`** | сворачиваемая секция | контекстный инспектор |
| **`StatTile` / `Pill`** | мелкие индикаторы (длительность, fps, статус) | топбар/исполнение |

## 4. Доменные — текущее и план декомпозиции

### editor/
- `PreviewPanel` (1405) → разнести: `PreviewCanvas` (рендер композита), `PreviewControls`
  (плей/скраб/зум), `PreviewOverlays` (transform-гизмо, spotlight, subtitle overlay).
- `InspectorPanel` (1005) → `ContextInspector` + секции: `TransformSection`,
  `SpeedSection`, `VolumeSection`, `AnimationSection`, `EffectsSection`,
  `TransitionSection`. Каждая — на `Field`/`PropertyRow`/`Slider`/`NumberField`.
- `TimelineEditor` (703) / `TimelineTrack` / `TimelineClip` → оставить структуру,
  перевести контролы на примитивы, ПКМ → `ContextMenu`.
- `KeyframeCurveEditor` (911) → выделить чистую логику кривых в композабл
  (`useBezierCurve`), оставить тонкий canvas-компонент.
- Subtitle* — собрать в контекстный инспектор как секции.

### assistant/
- `AssistantPanel` (784) → `AssistantPanel` (контейнер) + `ActivityFeed` (есть) +
  набор карточек (есть). Стрим — в `useAssistantStream` (есть). Переиспользовать как
  вкладку Copilot правого дока (см. `02`).

### execution/
- `ExecutionPanel` → сворачиваемая полоса под таймлайном; состояния loading/empty/error.

### plugins/
- `PluginManagerPanel` — full overlay panel (см. `02`), на примитивы.

## 5. Соглашения

- Имя примитива — `App<Name>.vue`. Доменные — без `App`, по роли.
- Props — типизированы; булевы — позитивные (`disabled`, не `notEnabled`).
- События — глаголы-намерения (`@trimClip`, `@setClipVolume`), не «onClick».
- Никаких `style="…"` с цветами; только утилиты/токены. Инлайн-`style` допустим
  только для вычисляемой геометрии (ширины клипов, позиции плейхеда).
- Каждый новый примитив сопровождается кратким примером использования в этом файле.
