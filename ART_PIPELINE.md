# Can you Survive — revisión del pipeline de arte e integración

## Estado y alcance

La estructura inicial y la escena de prueba están preparadas para Godot 4.7 .NET 8. No se incluyen texturas, spritesheets ni tiles de producción: las carpetas bajo `Assets/` son destinos para fuentes gráficas, no assets de ejemplo.

```text
Assets/
├── Environment/   # Suelos, atlas de tiles y elementos del escenario
├── Player/        # Spritesheets y gráficos del jugador
└── Enemies/       # Spritesheets y gráficos de enemigos
Scenes/
├── Player/        # PackedScenes de personajes jugables
├── UI/            # HUD y otros elementos de interfaz
└── World/         # Escena Main y recursos TileSet
Scripts/
└── Player/        # Controlador de movimiento
```

Mantén las fuentes de imagen en `Assets/` y los recursos construidos de Godot (`.tres`, `.tscn`) en `Scenes/` para separar contenido original de su configuración en el motor.

## Ensamblaje AEGIS y paleta

`Scenes/Player/Player.tscn` usa `AegisAssemblyBinder`, un agente de `AIOrchestrator`
que genera el chasis del jugador una sola vez desde `Data/Aegis/shapes_catalog.json`.
Los colores se asignan por pieza desde `Data/Aegis/art_direction_palette.json`;
`Assets/Materials/AegisBase.tres` conserva el shader toon y el contorno del estilo
existente. Los JSON describen geometría simple para el placeholder jugable, no
sustituyen modelos riggeados, animaciones ni materiales de producción. Esta
implementación no garantiza un objetivo de FPS: el rendimiento debe medirse en
hardware y escenas representativas.

## Paleta y legibilidad

- Escenario: carbón y gris oscuro, aproximadamente `#1A1A1C`–`#2B2D31`.
- Interfaz/acentos: verde de terminal y cian, por ejemplo `#3DAEE9`.
- Enemigos: silueta oscura con acentos rojo carmesí o ámbar para identificar amenazas.
- No uses solo el color para comunicar peligro: apóyalo con forma, animación, valor de luminancia y/o iconografía; comprueba contraste en juego y en distintas condiciones de pantalla.

Los valores son una dirección artística inicial, no una garantía automática de contraste accesible o lectura en todas las pantallas.

## Filtrado para pixel art

No hay que asumir que una única opción global de importación controla todos los casos. Para texturas pixel art:

1. Desactiva mipmaps en la importación cuando no se necesiten.
2. Usa filtrado `Nearest` en los nodos `CanvasItem`/`Sprite2D` o en el material 3D que muestre la textura.
3. Comprueba el resultado con la escala final, movimiento de cámara y escalado de ventana. El filtrado nearest evita interpolación borrosa; por sí solo no evita vibración por movimiento subpíxel.

## TileMapLayer frente a física 3D

`TileMapLayer` es un nodo 2D y sus polígonos usan el servidor de física 2D. No bloquean un `CharacterBody3D`. El proyecto conserva un `TileMapLayer_Optional2D` desactivado como plantilla de autoría 2D y proporciona en `MainGameplay.tscn` un suelo `StaticBody3D` con `BoxShape3D` para que el jugador 3D tenga colisión real.

El `EnvironmentTileSet.tres` deja configurada una capa de física 2D, pero no puede incluir polígonos por tile sin un atlas y tiles concretos. Al importar el atlas, configura región y colisiones en cada tile. Para escenario de juego 3D, crea geometría 3D y asigna `CollisionShape3D`/`StaticBody3D` (o usa `GridMap` con meshes y colisiones) en vez de esperar colisiones 3D del TileMapLayer.

## Escena inicial, lobby y controles

El arranque configurado actualmente en `project.godot` es `Scenes/UI/TitleScreen.tscn`.
Al continuar, `TitleScreenController` abre `Scenes/World/Main.tscn`, que instancia
`Scenes/UI/MainMenu.tscn` como lobby. Las opciones del lobby usan rutas existentes:

| Opción | Destino o comportamiento |
|---|---|
| Campaña | `CampaignMap.tscn`, mediante `GlobalManager` |
| Horda | `HordeCamp.tscn`, mediante `GlobalManager` |
| PvE / exploración libre | La antigua escena de juego, conservada como `Scenes/World/MainGameplay.tscn` |
| Duelo vs bots | `PvPvEArena.tscn`, cuyo controlador activa el participante de práctica offline |
| Hub SS Alluvion | `SSAlluvion.tscn`, mediante `GlobalManager` |
| Crear piloto, opciones y salir | `CharacterCreator.tscn`, `Options.tscn` y cierre del juego |

`MainGameplay.tscn` conserva el jugador, el suelo físico 3D, los límites, el contenedor de
entidades, el `SynerisSpawnManager`, la capa HUD y el `TileMapLayer_Optional2D` desactivado.
Los controles definidos son WASD y espacio para saltar. `Main.tscn` es ahora el contenedor
del lobby; no se cambió `project.godot`.

El lobby instancia el `P2PNetworkManager` existente y lo mantiene en el root entre cambios de
escena, junto al contenedor de jugadores remotos. Crear/unirse utiliza ENet y el puerto
configurado en la UI; la invitación copia `IP:puerto` para compartir fuera del juego. El
transporte disponible es conexión directa: matchmaking y traversal NAT siguen fuera del
alcance. La opción de solo local y las rutas de juego permanecen disponibles si falla la red.
El HUD de `PvPvEArena.tscn` se conecta al jugador que el modo crea dinámicamente. El HUD de
Horda es propio de `HordeModeController`; los eventos de oleada y boss se publican también
como señales del `EventBus` para las reacciones conectadas.

`Scenes/Modes/Campaign/CampaignGraph.tscn` no tiene referencias desde escenas/controladores:
se conserva como escena autónoma de prototipo y no se describe como mapa de campaña activo.
El flujo activo de campaña es el que llega a `CampaignMap.tscn`.

`PlayerController` aplica gravedad desde `physics/3d/default_gravity`, mueve en el plano XZ relativo a la orientación del jugador, acelera/desacelera de forma explícita y limita el salto al estado en suelo. La velocidad horizontal se aproxima por eje para evitar crear vectores/objetos temporales gestionados por C# en cada tick de física.

## Look-dev cinematográfico A.E.G.I.S.

`Scenes/VisualTests/AegisCinematicLookdev.tscn` es una escena autónoma para
comprobar render, materiales, iluminación y composición sin alterar la escena de
inicio del juego. Se ejecuta desde el editor con F6. A.E.G.I.S. usa geometría
placeholder con `aegis_cel_shade.gdshader` y el pase de contorno existente
`cell_shade_outline.gdshader`; Piloto y Reverso también son placeholders y deben
reemplazarse por modelos con licencia antes de una producción final.

Atajos de prueba: `C` alterna el plano de diálogo, `Escape` vuelve al plano
general, `R` activa furia y expulsión del piloto, y `Q` avanza Punto Cero y
reproduce una línea de Reverso en la consola. Mantén espacio en el aire para
usar el retropropulsor, limitado por combustible. Reverso comunica `Aguja
Carmesí`, `Mordida del Eco` y `Colapso de Punto Cero` mediante señales de
telegraph/resultado y pulsos de luz; el piloto y A.E.G.I.S. reciben daño a
través de `IDamageReceiver`. Los controladores están en
`Scripts/Combat/AegisController.cs`, `Scripts/Player/PilotController.cs`,
`Scripts/Enemies/ReversoAI.cs` y `Scripts/Visuals/DialogueCamera.cs`.

El shader unifica actores en una rampa toon de dos niveles y expone la paleta
`palette_mode` (`0`: acero industrial, `1`: magenta/carmesí de furia), con
sombras tinta-violeta, corte de luz nítido y tramado cruzado UV configurable.
Los materiales se marcan locales a la escena para que el modo furia de una
instancia no recoloree otras. Los renderers point-line existentes permanecen
disponibles para modos antiguos; este look-dev no los usa.

Los controladores de movimiento reutilizan sus vectores `Vector3` en el tick de
física y A.E.G.I.S. actualiza su objetivo de furia a intervalos de 0,25 s en vez
de enumerar el grupo de enemigos cada frame. Estas medidas reducen trabajo y
presión de asignaciones en los hot paths; no constituyen una garantía de cero
asignaciones gestionadas para todo el motor o para las llamadas de señales.

## Roster de capitanes y Omnios

`Scenes/VisualTests/JineteRosterLookdev.tscn` presenta Nightmare, The Reaper,
las tres variantes originales de Breeder y Omnios usando geometría procedural
placeholder con el shader toon/hatching. Las escenas de capitán individuales
usan `JineteCaptainController`, implementan `IDamageReceiver`, validan daño
finito, telegraph de ataque y emiten señales de presión mental/spawn de brood.
Las Breeders crean hasta cuatro spawnlings activos desde `Enemy.tscn`.

`Scenes/Enemies/JineteCaptainDirector.tscn` es un router opcional para el
`JineteDirectorAI` existente: conserva sus ciclos/eventos, alterna las tres
Breeders, resuelve las escenas de Nightmare/Reaper/Reverso y avanza el ciclo
cuando el capitán actual emite derrota. Omnios conserva el contrato público
`TakeDamage`, añade `IDamageReceiver`, transiciones señalizadas en cuatro actos
y ataques telegrafiados cuya presión escala por fase. Los meshes son
prototipos geométricos; no reemplazan modelos con licencia ni constituyen arte
de producción.

Los ganchos periféricos permanecen en los sistemas existentes: `WeatherSystem`
publica clima/visibilidad (consumidos por enemigos y memoria), `VehicleManager`
mantiene la flota de cuatro chasis y su ciclo de escenario, `ShelterCampController`
consume ese manager para gestión/hangar, y `BonusStageController` lee selección,
estadísticas y ciclo de bonus stage. Esta entrega no cambia esos flujos.

## Revisión de conformidad

| Área | Estado | Nota |
|---|---|---|
| Carpetas de assets | Preparado | Directorios separados; no se inventan ni incluyen texturas. |
| Paleta de arte | Guía | Requiere validación visual y de contraste con assets reales. |
| Render cinematográfico | Prototipo listo | Look-dev 3D ejecutable por separado; sustituir los meshes placeholder para producción. |
| Combate A.E.G.I.S./Reverso | Prototipo funcional | Furia, tres ataques con telegraph, daño, colapso y eyección tienen señales de prueba. |
| Pixel art | Procedimiento definido | Nearest y mipmaps se verifican según tipo de nodo/material. |
| Movimiento del jugador | Implementado | Script C# y escena Player con cápsula y cámara. |
| Colisión del escenario | Funcional en 3D | Suelo `StaticBody3D`; todavía no hay un tileset con arte final. |
| TileMapLayer | Auxiliar 2D | No sustituye colisiones para cuerpos 3D. |

## Anexo: auditoría estática y deuda técnica

### Referencias res:// rotas
- `Scripts/MantisVisionPostProcess.gd:4` declara `SHADER_PATH := "res://godot/shaders/mantis_vision_post_process.gdshader"`, pero el recurso está en `res://Shaders/mantis_vision_post_process.gdshader` (la constante `PROJECT_ROOT_SHADER_PATH` ya apunta a la ruta correcta). El post-process del visor Mantis no se carga actualmente.

Rutas con placeholders (por diseño, no rotas): `res://Assets/References/Bosses/{boss.ReferenceImage}`, `res://Data/Localization/{locale}.json`, `res://Data/Points/{structureId}.json`.

### Piezas huérfanas (sin referencias en escenas/scripts)
- `Scenes/Modes/Campaign/CampaignGraph.tscn`: no es instanciada en ninguna escena.
- `Scripts/World/BreachEventManager.cs`: no referenciado por ninguna escena/script.
- `Scripts/World/BreachContainmentManager.cs`: no referenciado por ninguna escena/script.
- `Scripts/World/AlluvionDeformationBinder.cs`: solo referenciado por `Tests/SaveDataTestRunner.cs` y por un comentario en `AlluvionSnapshot.cs`; no está montado en ninguna escena de juego.

### Señales/eventos de EventBus sin suscriptores productivos (eventos C# `On...`)
- `OnSquadMemberSwitched`
- `OnLootDropped`
- `OnErrorLogged`
- `OnHordeWaveCompleted`
- `OnHordePermanentBossRewardGranted`
- `OnWorldEventChanged`
- `OnAegisTalkback`
- `OnPlayerProfileChanged`
- `OnPvPvEBossHealthChanged`
- `OnPvPvEBossDefeated`
- `OnPvPvEMinibossEventReceived`
- `OnPvPvECoverDestroyed`

Los signals de Godot (`AegisTalkbackChanged`, `HordePlanChanged`, `WorldEventChanged`, `HordeWaveStarted`, `HordeWaveProgress`, `HordeWaveCompleted`, `HordeBossSpawned`, `PvPvEBossHealthChanged`, `PvPvEBossDefeated`) sí tienen suscriptor en `PlayerCharacter/front_contract_bridge.gd`.

### Nombres de señal que no existen
- `SliceVignetteRequested` y `SliceBiomeChanged` no existen a nivel de señal. En `HordeModeController` hay un nodo placeholder `SliceVignettePlaceholder` y la propiedad `CurrentSliceBiomeId`.

### Ítems diferidos por falta de gameplay
| Ítem | Estado |
|---|---|
| Rescate VIP | La geometría del edificio VIP existe (`VIPRescueDefenseBuilding`, entradas de 4.5 m / 4.2 m libre, plaza y pasillos); falta la mecánica de rescate. |
| Pickups | Existen pickups en `BonusStageController` (capacidad 12, intervalo 1.4 s) y `PlayerController.TryPickupObject()`; falta integración en los modos principales. |
| Escritura de AlluvionSaveData | El modelo `AlluvionSaveData` existe (`SaveSchema`, `GameSaveData`, serialización en tests) pero no hay escritura/integración en el flujo de guardado/playthrough. |
| Fuente de fatiga | No existe fuente de fatiga en el proyecto; el HUD conserva `--` en FATIGUE (no se inventó mecánica). |
