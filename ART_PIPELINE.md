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

## Revisión de conformidad

| Área | Estado | Nota |
|---|---|---|
| Carpetas de assets | Preparado | Directorios separados; no se inventan ni incluyen texturas. |
| Paleta de arte | Guía | Requiere validación visual y de contraste con assets reales. |
| Pixel art | Procedimiento definido | Nearest y mipmaps se verifican según tipo de nodo/material. |
| Movimiento del jugador | Implementado | Script C# y escena Player con cápsula y cámara. |
| Colisión del escenario | Funcional en 3D | Suelo `StaticBody3D`; todavía no hay un tileset con arte final. |
| TileMapLayer | Auxiliar 2D | No sustituye colisiones para cuerpos 3D. |
