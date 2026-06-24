# Director Vue 3 Frontend

Vue 3 + TypeScript + Vite — основной frontend для Director (AI-assisted video editor).

## Быстрый старт

```bash
npm install
npm run dev      # dev server на localhost:5173
npm run build    # type-check + production сборка
npm run preview  # preview production сборки
```

## Технологический стек

| Технология | Назначение |
|---|---|
| **Vue 3** (Composition API, `<script setup>`) | Фреймворк |
| **TypeScript 6** | Типизация |
| **Vite 8** | Сборка и dev server |
| **Pinia** | Управление состоянием |
| **Vue Router 4** | Навигация |
| **Tailwind CSS 4** | Стилизация |
| **VueUse** | Утилиты composables |

## Структура проекта

```
src/
├── main.ts                    # Точка входа
├── App.vue                    # Корневой компонент (RouterView)
├── style.css                  # Глобальные стили (Tailwind + кастомные)
├── router/                    # Маршрутизация
│   └── index.ts               # Routes + guards
├── stores/                    # Pinia stores (глобальное состояние)
│   ├── auth.ts                # Аутентификация
│   ├── project.ts             # Проекты и assets
│   ├── patch.ts               # Edit patches
│   ├── execution.ts           # Render execution
│   ├── assistant.ts           # AI assistant
│   └── commandPalette.ts      # Ctrl+P command palette
├── services/                  # API сервисы (TODO: вынести из stores)
│   └── ...
├── composables/               # Shared composables
│   ├── useApiClient.ts        # HTTP клиент (будет заменён services/)
│   ├── useAuth.ts             # Auth state (deprecated — migrate to stores/)
│   ├── useHotkey.ts           # Глобальные горячие клавиши
│   ├── useModal.ts            # Система модальных окон
│   ├── useSignalR.ts          # TODO: SignalR real-time
│   └── useWorkspace.ts        # TODO: Workspace layout state
├── types/                     # TypeScript интерфейсы (Backend DTO)
├── pages/                     # Страницы-роуты
│   ├── auth/
│   │   ├── LoginPage.vue
│   │   └── AuthCallbackPage.vue
│   └── director/
│       ├── DirectorHubPage.vue
│       ├── DirectorEditorPage.vue
│       └── DirectorGuidePage.vue
├── features/                  # Feature modules (сценарии)
│   ├── editor/                # Редактор (TODO: разбить из pages)
│   ├── projects/              # Управление проектами
│   ├── assistant/             # AI ассистент
│   └── modals/                # Модальные окна
├── components/                # Переиспользуемые компоненты
│   ├── ui/                    # UI kit
│   ├── layout/                # Layout (AppShell, AppTopbar)
│   └── assistant/             # Assistant компоненты
├── utils/                     # Утилиты (format, validation, json)
└── assets/                    # Статика
```

## Правила разработки

- **Типизация**: никаких `as any`, `@ts-ignore`, `@ts-expect-error`. Все DTO строго типизированы.
- **Импорты**: используй `@/` alias. Относительные импорты только внутри feature.
- **Стили**: Tailwind utility classes. Кастомный CSS только для сложных анимаций (Timeline анимации).
- **Состояние**: Pinia для глобального, `ref`/`reactive` для локального. Без дублирования.
- **Обработка ошибок**: Все catch блоки должны обрабатывать ошибку — toast или store.error.
- **Feature-first**: Каждый feature модуль самодостаточен. Минимум cross-feature зависимостей.

