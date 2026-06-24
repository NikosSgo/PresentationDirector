# Архитектура кода

> Как разнести god-компоненты, убрать boilerplate и зафиксировать границы
> stores / composables / services / components.

## Статус реализации

**Сделано (Фаза 4, ядро):**
- `composables/useDirectorOperations.ts` — `apply(ops, {success, error})` инкапсулирует
  весь boilerplate патч-операций; N операций = одна атомарная undo-группа.
- `utils/toError.ts` + перевод `catch (e: any)` → `catch (e: unknown)` в DirectorEditorPage.
- ~22 хендлера переведены на `ops.apply`; `DirectorEditorPage` 1556 → 1167 строк.
- удалён мёртвый `removeOp` / `useRemovePatchOperation`.

**Сделано (доп. итерация):**
- вынесены `useExecutionRealtime`, `useKeyframeEditors`, `useSubtitleSync`
  (DirectorEditorPage 1556 → 1015 строк);
- `catch (e: any)` → `unknown` + `toError` по всему проекту (Hub/модалки/Assistant/Execution);
- `InspectorPanelModal` → `DiagnosticsModal` (устранение путаницы имён; это диагностика, не дубль).

**Отложено (большие проходы, делать по одному с проверкой):**
- вынос `useEditorCommands` (палитра+хоткеи; тяжёлый DI) и `useEditorBootstrap`;
- декомпозиция `PreviewPanel` (1405) / `InspectorPanel` (1005) / `KeyframeCurveEditor` (911).

## 1. Слои и направление зависимостей

```
components (page → container → presentational)
      │ вызывает
composables (use*)  ──────────────┐
      │ читает/пишет              │ вызывает
stores (pinia)                    │
      │                           ▼
      └────────────► services (HTTP/SignalR) ──► API
```

- **components**: UI и обработка пользовательских событий. Никакого прямого `fetch`.
- **composables**: оркестрация многошаговых операций, wiring, реактивные деривации.
- **stores**: состояние клиента (выделение, undo/redo, таймлайн-проекция).
- **services**: транспорт. Чистые функции запросов; без состояния Vue.
- **server-state** (Pinia Colada `use*Data`): кэш серверных данных; синхронизируется
  в stores как единый источник для компонентов (паттерн уже применён).

## 2. Главная цель: `useDirectorOperations()`

`DirectorEditorPage` содержит ~25 функций `handle*`, повторяющих один и тот же
boilerplate. Сейчас:

```ts
async function handleSetClipVolume(clipId, volume) {
  editorStore.startActionGroup()
  try {
    const patch = await ensureDraftPatch(pid)
    if (!patch) return
    const payload = { targetOperationId: clipId, volume }
    const opData = { operationType: OP.SET_CLIP_VOLUME, operationVersion: 1, pluginKey: null, payloadJson: JSON.stringify(payload), outputs: null }
    await addOp.mutateAsync({ patchId: patch.patchId, operation: opData })
    editorStore.pushOperationToGroup(opData)
    timelineStore.bumpEpoch()
    editorStore.endActionGroup()
  } catch (e: any) {
    editorStore.cancelActionGroup()
    console.error(...); toast.error(...)
  }
}
```

Цель — один движок плюс тонкие обёртки:

```ts
// composables/useDirectorOperations.ts
export function useDirectorOperations(projectId: MaybeRefOrGetter<string>) {
  // ensureDraftPatch, addOp, stores — внутри

  /** Атомарно применить N операций как одну undo-группу. */
  async function apply(
    ops: OperationInput[],
    opts: { success?: string; error?: string } = {},
  ): Promise<boolean> {
    editorStore.startActionGroup()
    try {
      const patch = await ensureDraftPatch(toValue(projectId))
      if (!patch) { editorStore.cancelActionGroup(); return false }
      for (const op of ops) {
        const opData = makeOp(op)              // дефолты version/pluginKey/outputs + JSON.stringify
        await addOp.mutateAsync({ patchId: patch.patchId, operation: opData })
        editorStore.pushOperationToGroup(opData)
      }
      timelineStore.bumpEpoch()
      editorStore.endActionGroup()
      if (opts.success) toast.success(opts.success)
      return true
    } catch (e: unknown) {
      editorStore.cancelActionGroup()
      const msg = toError(e).message
      console.error('[directorOp]', msg)
      toast.error(opts.error ?? msg)
      return false
    }
  }

  return {
    apply,
    setClipVolume: (id, volume) => apply([op(OP.SET_CLIP_VOLUME, { targetOperationId: id, volume })]),
    setClipSpeed:  (id, speed)  => apply([op(OP.SET_CLIP_SPEED,  { targetOperationId: id, speed })]),
    // … остальные ~25 как одна строка каждая …
  }
}
```

Эффект:
- ~700 строк хендлеров → ~80.
- Ripple-логика (trim/remove) строит массив `ops` и передаёт в один `apply` —
  по-настоящему атомарная undo-группа вместо ручного push в цикле.
- `makeOp`/`op` централизуют дефолты (`operationVersion:1`, `pluginKey:null`,
  `outputs:null`, `JSON.stringify(payload)`).

## 3. Разбор `DirectorEditorPage` (1550 → тонкий контейнер)

Вынести в композаблы; в странице оставить только композицию layout + проброс
событий.

| Новый модуль | Содержимое (сейчас в странице) |
|---|---|
| `useEditorBootstrap(projectId)` | загрузка projects/assets/patches/executions, синк в stores, `isDataReady`, guard на несуществующий проект, preview/source blob-URL + cleanup |
| `useExecutionRealtime(projectId)` | вся подписка SignalR (`status.changed`/`node.status`/`node.progress`/`activity.appended`) + debounce-refetch |
| `useEditorCommands(...)` | регистрация команд палитры и хоткеев (`Ctrl+P/S/Z/Y`) |
| `useDirectorOperations(projectId)` | все операции патча (см. §2) |
| `useKeyframeEditors()` | состояние value/curve редакторов (open/close/props) |
| `useSubtitleSync(projectId)` | авто-восстановление VTT, load/apply субтитров |

Страница после рефактора ≈ 200–300 строк: инстанцирует композаблы, рендерит
`<EditorWorkspace>` с доками, монтирует оверлеи.

Опционально выделить презентационный `EditorWorkspace.vue` (чистый layout доков),
чтобы страница занималась только данными.

## 4. Обработка ошибок

- Завести `utils/toError.ts`: `unknown → Error` (нормализация message).
- Заменить `catch (e: any)` → `catch (e: unknown)` + `toError(e)`.
- Единый паттерн: `console.error('[scope]', msg)` + `toast.error(...)`.
- Включить eslint-правило против `any` в новом коде.

## 5. Границы stores (зафиксировать)

- `editor` — выделение, undo/redo-группы, playhead, ripple/snapping флаги, активный VTT.
- `timeline` — проекция клипов/треков/переходов из патчей, `epoch`.
- `patch` — драфт-патч и список патчей (синк из server-state).
- `project`/`execution`/`plugin`/`assistant`/`subtitle`/`commandPalette` — по домену.
- Правило: компоненты читают stores; мутации состояния-патчей идут только через
  `useDirectorOperations` (не дёргают `addOp` напрямую).

## 6. Типы и сервисы

- Починить рассинхрон: `assistantService` (нет `PauseRemovalPlan`, `applyPauseRemoval`),
  `projectService` (нет `ensureBlobUrl`) — выровнять типы/экспорты, добиться зелёного
  `vue-tsc -b`.
- Сервисы — чистые: возвращают типизированные данные/ошибки, без `toast`/UI.

## 7. Гигиена репозитория

- `frontend-vue/*.mjs` (`playwright-test`, `debug-click`, `test-split-merge*`) и
  `__tests__/*.mjs` → собрать в `tests/` (или удалить устаревшее); прогон —
  отдельной командой, не в корне.
- Скриншоты (`*.png`/`*.mp4`/`*.webm`) из корня репозитория → в `.gitignore` или
  отдельную папку артефактов.
- `SUBTITLE_PLAN.md` → перенести в `docs/` рядом с этим набором.

## 8. Порядок исполнения (безопасный)

1. `toError` + точечно `useDirectorOperations`, мигрировать хендлеры пачками,
   проверяя сборку после каждой пачки.
2. Вынести bootstrap/realtime/commands в композаблы.
3. Декомпозировать `PreviewPanel` и `InspectorPanel` (см. `03`).
4. Чистка типов сервисов и репо-гигиена — можно параллельно.

Каждый шаг: `vue-tsc -b` + `eslint` + `build` + запуск фронта.
