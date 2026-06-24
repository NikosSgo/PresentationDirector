# Chat Contracts

Эта папка является публичной границей интеграции фичи `Chat`.

Другие фичи могут ссылаться на эти контракты. Они не должны ссылаться на `Chat.Domain`, `Chat.Application`, `Chat.Infrastructure` или `Chat.Presentation`.

## Структура

```text
Contracts/
  ChatContract.cs    Общий словарь, permissions и actor identity.
  ChatMessages.cs    Входящие команды и исходящие события.
```

## Ментальная модель

`Chat` владеет чатами, сообщениями, участниками, ролями, доступными фичами и жизненным циклом сообщений.

Другие фичи владеют своими акторами и решениями:

- `Chat` знает actor type `bot.llm`, а `LlmBridge` решает, когда бот должен отвечать.
- `Support` будет владеть `support.operator` и правилами назначения операторов.
- `Bots` будет владеть bot-specific triggers, mentions и slash commands.

Интеграция с Chat идёт в двух направлениях:

- Command в Chat, когда другая фича просит Chat выполнить действие.
- Event из Chat, когда другая фича реагирует на уже произошедший факт.

## Actors

Каждый отправитель сообщения описывается через `ChatActorModel`:

```csharp
public sealed record ChatActorModel(string Type, string Id);
```

Встроенные actor types, которыми владеет Chat:

```text
user
system
```

Actor type - это строковая часть идентичности отправителя, а не plugin/registry contract.
Chat не регистрирует внешние actor types; он принимает actor identity и применяет свои правила доступа.

При создании чата внешняя фича передаёт:

- какие `ChatFeature` включены в конкретном чате;
- какие `ChatPermissions` есть у участников;
- каких пользователей нужно добавить в участники.

`Chat` не использует отдельный `ChatType`. Поведение чата определяется сочетанием включённых фич и прав участников внутри конкретного чата.

## Inbound Commands

`ChatActorSendMessageCommand` - публичный write-contract для сценариев вне controller flow:

```text
ChatActorSendMessageCommand
  ChatId
  Sender
  MessageText
  ReplyToMessageId
  CorrelationId
```

Используем его для LLM bots, workflow bots, system messages, support operators и будущих интеграций.
Пользовательский actor должен соответствовать участнику чата с правом записи; непользовательский actor может писать только если чат активен и поддерживает отправку сообщений.

HTTP user flow может иметь presentation-specific request DTO, но должен маппиться в application use case Chat, а не дублировать бизнес-правила.

## Outbound Events

`Chat` публикует integration events только после сохранённого изменения состояния:

```text
ChatCreated
ChatMessageSent
ChatMessageEdited
ChatArchived
```

Domain events внутри `Chat.Domain` являются внутренней деталью. Integration events в этой папке являются стабильной границей для других фич.

## Текущий LLM Flow

```text
User sends message
Chat persists message
Chat publishes ChatMessageSent
LlmBridge handles ChatMessageSent
LlmBridge calls the Python LLM endpoint
LlmBridge sends ChatActorSendMessageCommand with sender bot.llm
Chat persists bot message
```

## Правила

- Не использовать `ChatDbContext` из другой фичи.
- Не использовать `Chat.Domain` types из другой фичи.
- Не публиковать Chat domain events напрямую из presentation code.
- Если другой фиче нужен стабильный путь интеграции, добавить новый public command/event сюда.
