# Syneris — arquitectura y modos de juego

## Modos

`GameModeManager` modela `Campaign`, `HordeSurvival` y `OpenWorldPvPvPvE`, publica cambios como señal y emite el evento de Syneris `game.mode.*`. El `SynerisSpawnManager` evita el spawn automático en campaña; en hordas filtra vehículos y en mundo abierto permite el catálogo completo. Los objetivos de campaña y las bases MOBA aún necesitan escenas/reglas de contenido.

## Flujo de observaciones

```text
PlayerController / sistemas de salud y mundo
    -> SynerisAnchor
    -> Orchestrator.SubmitObservation
    -> SynerisDaemon (cola circular fija de 128 observaciones; hasta 16 por frame)
    -> SynerisDirector
       -> TensionManager
       -> EvolisEthics
       -> SocialField
       -> WorldResponder
       -> WorldMemory (anillo fijo de 32 etiquetas)
    -> Orchestrator señales y SynerisSpawnManager
```

`SynerisAnchor` ofrece métodos tipados para inputs, tags biométricos y eventos del mundo. El controlador del jugador publica transiciones de input; sistemas de daño, dilemas o facciones pueden publicar sus eventos a través del mismo anchor. No se simula una fuente biométrica física: conectar sensores externos requeriría una integración propia y control de privacidad.

La cola tiene capacidad finita para evitar crecimiento de memoria sin límite. Si está llena, la observación se rechaza y se registra una advertencia. La API es para llamadas en el hilo principal de Godot; no está diseñada como cola concurrente para productores de hilos externos.

## Entidades móviles y datos

- `MobileEntityController` proporciona salud, percepción con intervalo, movimiento, distancia mínima de ataque y señales de daño/ataque/destrucción.
- `VehicleController` añade seguimiento visual de torreta y movimiento volador 3D cuando el perfil desactiva gravedad.
- `RobotController` implementa comportamientos Pursue, KeepDistance, Strafe y Charge.
- `MobileUnitProfile` configura ocho arquetipos sin duplicar scripts: auto blindado, camión mutante, moto ágil, vehículo volador, robot guardián, robot explosivo, robot pesado y dron de apoyo.
- `Scenes/Entities/Vehicle.tscn` y `Robot.tscn` son raíces lógicas con colisión; los modelos/mallas/materiales se agregan como hijos visuales, fuera de `Content/Syneris/Profiles`.

La distancia de separación del perfil es actualmente un mínimo respecto al objetivo, no un sistema de avoidance entre unidades. El avoidance de vecinos debe añadirse con una grilla espacial o una política de navegación medida para el límite de población objetivo.

## Spawn procedural escalonado

`SynerisSpawnCatalog.tres` enlaza definiciones de aparición con escenas y perfiles. `SynerisSpawnManager` calcula el presupuesto de amenazas y el intervalo desde la tensión, respeta los umbrales/cupos por definición y el máximo global, carga cada `PackedScene` en segundo plano y solo instancia una unidad cada intervalo en el hilo principal. `RequestSpawn(count)` permite solicitudes explícitas con una cola limitada.

Al añadir variantes nuevas, crea un `MobileUnitProfile.tres`, una definición de spawn y agrega la definición al catálogo. Los límites y umbrales actuales son valores iniciales de balance, no balance final.

## Combate, armas y colosos

`WeaponController` es la base para armas; `HitscanWeaponController` hace ray queries y `ProjectileController` barre el segmento de movimiento para no atravesar objetivos a alta velocidad. El daño busca receptores `IDamageReceiver`. `TemporalField` aplica escalas temporales apilables a mobs; `GravitationalCollapse` aplica impulsos en intervalos y el nivel de presentación/FX se conecta mediante señales o escenas de impacto.

`ColossalEntity` es un móvil de alta salud con patrones de ataque señalizados y RPC autoritativo; `ColossalWeakPoint` amplifica daño y puede desactivarse al vaciar su salud. La escena contiene weakpoints y una malla placeholder, no arte final. Las animaciones, loot y habilidades que creen campos necesitan conectores de juego/FX adicionales.

## Música adaptativa

`MusicManager` vive junto al `Orchestrator` en `Scenes/Autoload/Orchestrator.tscn` y mezcla cuatro pistas en bucle independientes: ambiente, intensidad, percusión y textura distorsionada. Los stems se asignan a `AmbientTrack`, `IntensityTrack`, `PercussionTrack` y `DistortionTrack` desde el Inspector; cada recurso de audio debe tener activado el loop si se espera reproducción continua. Actualmente el proyecto no incluye audio final, por lo que los reproductores quedan inactivos hasta asignar recursos. La tensión del Orchestrator se suaviza en tiempo real para controlar niveles y umbrales sin cambiar el delta global de física.

Los eventos `combat.started`, `combat.ended`, `boss.encounter.started` y `boss.encounter.ended` ajustan el énfasis de combate. Los sistemas de juego también pueden llamar `SetCombatIntensity` y `SetBossIntensity` con valores entre 0 y 1. Los cambios de modo Campaign/Horde/OpenWorld aportan una variación moderada. Para mantener ataques rítmicos sincronizados, la implementación mezcla stems y no altera el pitch ni el tempo de las pistas.

## ENet y autoridad

`P2PNetworkManager` abre o se une a un host ENet, muestra avatares remotos, envía snapshots de jugadores a 20 Hz por canal unreliable-ordered y aplica límites de tasa/desplazamiento a snapshots y rayos hitscan. La topología es **host-listen + clientes**, no P2P totalmente descentralizado: el host autoriza hitscan y los clientes necesitan acceso de red al host. No incluye NAT traversal/relay, descubrimiento de sesión, autenticación, rollback ni protección anticheat completa.

La replicación de posición de jugadores es un prototipo. Aún no se replican estados completos de NPCs, proyectiles, salud, objetos MOBA ni snapshots masivos; estos requieren IDs de red estables, serialización por lotes, presupuesto de ancho de banda y pruebas de carga antes de afirmar soporte de arena masiva. Las armas hitscan de cliente se procesan en host; el spawner de proyectiles cliente se rechaza explícitamente por ahora para no simular autoridad incompleta.

`export_presets.cfg` contiene el destino Windows `build/windows/CanYouSurvive.exe`. Para producir el binario autocontenido de C# se requiere Godot .NET 4.7 y las plantillas oficiales de exportación; la compilación `dotnet build` solamente genera el assembly del juego.

## Restricciones de contenido y Unreal

Las etiquetas `BP_Syneris_*`, StateTrees y DataAssets se traducen aquí a nodos/recursos Godot (`SynerisAnchor`, `SynerisDaemon`, `SynerisDirector`, `.tres`) y señales/API C#. No se crean Blueprints ni se mezcla runtime de Unreal con Godot. `Assets/` almacena fuentes visuales; `Content/Syneris/` contiene perfiles y definiciones de datos; scripts y escenas permanecen en `Scripts/` y `Scenes/`.
