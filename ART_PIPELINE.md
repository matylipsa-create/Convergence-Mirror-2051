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

`TileMapLayer` es un nodo 2D y sus polígonos usan el servidor de física 2D. No bloquean un `CharacterBody3D`. El proyecto conserva un `TileMapLayer_Optional2D` desactivado como plantilla de autoría 2D y proporciona en `Main.tscn` un suelo `StaticBody3D` con `BoxShape3D` para que el jugador 3D tenga colisión real.

El `EnvironmentTileSet.tres` deja configurada una capa de física 2D, pero no puede incluir polígonos por tile sin un atlas y tiles concretos. Al importar el atlas, configura región y colisiones en cada tile. Para escenario de juego 3D, crea geometría 3D y asigna `CollisionShape3D`/`StaticBody3D` (o usa `GridMap` con meshes y colisiones) en vez de esperar colisiones 3D del TileMapLayer.

## Escena inicial y controles

`Scenes/World/Main.tscn` es la escena principal configurada en `project.godot`. Incluye el jugador, el suelo físico 3D, el contenedor de entidades, la capa HUD y el TileMapLayer auxiliar desactivado. Los controles definidos son WASD y espacio para saltar.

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
