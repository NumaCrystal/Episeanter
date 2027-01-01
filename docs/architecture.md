# Архитектура и сеть

## Сборки

| Сборка | Ссылается на |
| --- | --- |
| `Episeanter.Content.Shared` | Mirror |
| `Episeanter.Content.Server` | Shared, Mirror |
| `Episeanter.Content.Client` | Shared, Mirror, Input System, URP |

Файл сборки Shared называется `Episeanter.Shared.asmdef`, хотя сама она `Episeanter.Content.Shared`.

## Запуск

1. `ServerBootstrap` и `ClientBootstrap` до загрузки сцены добавляют модули в `NetModules.Server` и `NetModules.Client`.
2. `ESNetworkManager` запускает и останавливает их вместе с сервером или клиентом.
3. Модуль (`ServerGridModule`, `ClientGridModule`) регистрирует обработчики сообщений и хранит гриды по `netId`.

`TileRegistry`, `TileVisuals` и `GridSettings` это синглтоны на сцене. Если объекта нет, `Instance` бросает исключение.

## EventBus

`Content.Shared/Events/EventBus.cs`, события это структуры с `IEvent`.

- Шина общая на процесс. В обработчике проверяй, твой ли это грид: `GridSystem.IsGridEqual(this, e.GridNetId, out _)`.
- На хосте у грида две `GridData`, серверная и клиентская, с одним `GridNetId`. Поэтому одно изменение тайла приходит дважды, обработчик должен это пережить.
- `PlaceTileEvent` и `RemoveTileEvent` приходят сразу при изменении данных, меш в этот момент старый. Если нужен готовый меш, жди `GridMeshRebuiltEvent`. Он есть только на клиенте и приходит не чаще раза за кадр на грид.
- Порядок обработчиков задаёт `EventPriority`: сначала `Highest`.

## Как идёт изменение тайла

1. `GridClickInteraction` вызывает `ClientGridSystem.RequestPlace` или `RequestDamage`. Клиент заранее проверяет `GridRules`, чтобы не слать лишнего.
2. `ServerGridModule` проверяет запрос ещё раз и меняет `GridData`.
3. `ServerGridSystem` копит изменения и в `LateUpdate` шлёт их всем в `TilesChangedMessage`, не больше 512 за сообщение.
4. Клиент применяет их к своей `GridData`, `GridRenderer` перестраивает задетые чанки.

Новый клиент шлёт `GridSnapshotRequest` с `TileRegistry.Hash` и получает `ChunkDataMessage` по чанкам. Если хеш не совпал, сервер молча не отвечает, и грид у клиента остаётся пустым.

## Как добавить

**Сообщение.** Структура с `NetworkMessage` в `GridMessages.cs`, обработчик в `RegisterHandlers` и снятие в `UnregisterHandlers` нужного модуля. Запрос клиента всегда проверяй на сервере, в том числе числа на NaN и бесконечность. После смены формата сервер и клиентов обновляют вместе.

**Тайл.**
1. Создай `TileDefinition` в `Assets/Episeanter/Tiles`.
2. Добавь его с новым ID в `TileRegistry` на сцене. ID 0 означает пустоту.
3. Добавь материалы верха и бока с тем же ID в `TileVisuals`.

**Серверная система.** Если ей нужны сообщения, сделай `INetModule` и добавь его в Bootstrap.
