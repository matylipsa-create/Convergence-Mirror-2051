# CONVERGENCE: MIRROR 2051

> "No somos máquinas. Somos evolución."

<p align="center">
  <img src="Arts/StoreImages/logo.png" alt="Convergence Mirror 2051 logo" width="900" />
</p>

<div align="center">
  <img src="Arts/StoreImages/icon.png" alt="Convergence Mirror 2051 icon" width="180" />
</div>

Un juego de acción / supervivencia en mundo abierto con una estética de ciencia ficción brutal, mutaciones biomecánicas y supervivencia en una realidad rota. Este proyecto está construido en Godot 4.7 con C# y .NET 8, con foco en una arquitectura modular, orquestación, progresión y una experiencia de combate de alto impacto.

## 📖 Lore

El 4 de julio de 2051, el motor FQuantum de la SS Aluvión explota en Ginebra y abre una brecha temporal. El jugador es un Operador atrapado en la paradoja de 1500 años, forzado a sobrevivir entre mutaciones biomecánicas, ecos distorsionados, colapsos dimensionales y enemigos que parecen desafiarlos desde el futuro y el pasado al mismo tiempo.

Este proyecto toma inspiración de los grandes pilares del género: movilidad de Titanfall, peso de mecha en Hawken / Front Mission, respuesta de Souls-like, flujo y estilo de Devil May Cry, tensión espacial de Left 4 Dead y la lógica de extracción / progresión de un shooter moderno.

## 🎮 Gameplay loop

- Exploración táctica y supervivencia en mapas de ruptura.
- Combate con movimiento vertical, evasión y presión sostenida.
- Mutaciones que cambian el estilo de juego y la resistencia.
- Hordas, eventos de crisis y entornos dinámicos.
- Progresión de campaña, recompensas permanentes y repetición de partidas.
- Modo de arena y sistemas de horda con lógica ligada al estado del mundo.

## 🧩 Arquitectura del proyecto

El repositorio ya está pensado para una arquitectura de orquestación, no solo para un prototipo estático. La lógica principal está organizado con una separación clara entre:

- Orquestador central (`Scripts/Core/Orchestrator.cs`)
- Director de campaña (`Scripts/Core/CampaignDirector.cs`)
- Carga de subsistemas (`Scripts/Core/SubsystemLoader.cs`)
- Estado y transición (`Scripts/Core/SubsystemStateManager.cs`, `Scripts/Core/SubsystemTransitionManager.cs`)
- Persistencia (`Scripts/Core/Persistence/SaveManager.cs`)
- Eventos globales (`Scripts/Core/EventBus.cs`)
- Sistema de progreso / mutantes (`Scripts/Progression/MutagenSystem.cs`)
- Lógica de IA y gambits (`Scripts/AI`)
- Modos de juego (`Scripts/Modes`)

### Mi opinión sobre el Orquestador

Sí, el Orquestador debería ser el centro de coordinación, pero no debe hacer todo. La mejor estructura es esta:

- `Orchestrator` = coordina estados globales, transiciones, dependencias, flujo del juego.
- `EventBus` = desacopla sistemas y evita acoplamiento directo.
- `SubsystemLoader` / `SubsystemStateManager` = control real de carga / descarga / activación.
- `CampaignDirector` = lógica de campaña y contenido.
- Sistemas específicos = IA, audio, mutaciones, arte, física, networking.

En otras palabras: Orquestador sí, pero no como una "god object". Si se deja demasiado pesado, termina mezclando responsabilidades y se vuelve difícil de mantener.

## 🖼️ Showcase visual

La base visual del repositorio ya incluye recursos reutilizables para presentar el juego en GitHub y en pitch decks. A continuación una selección de activos disponibles en el proyecto:

<p align="center">
  <img src="Assets/godotnaut_0.png" alt="Godot character asset" width="420" />
  <img src="PlayerCharacter/HUD/crosshair.png" alt="Crosshair asset" width="120" />
</p>

> Nota: El repositorio no tiene actualmente una carpeta llamada `Assets/References`. La referencia visual real y usable está distribuida en `Arts/StoreImages`, `Assets/Art`, `Assets`, y recursos del proyecto. Eso es más robusto para una presentación pública que depender de una carpeta inexistente.

## 🚀 Estado del proyecto

- Fase: prototipo / pre-alpha funcional
- Motor: Godot 4.7
- Lenguaje principal: C#
- .NET: 8
- Renderer: GL Compatibility
- Enfoque: modularidad, jugabilidad, progresión y escalabilidad técnica

## 🛠️ Cómo ejecutar

1. Clonar el repositorio.
2. Abrir el proyecto con Godot 4.7 (Mono).
3. Instalar .NET 8 SDK.
4. Cargar la escena principal o el nivel de combate desde `Scenes`.

### Escenas relevantes

- `Scenes/UI/MainMenu.tscn`
- `Scenes/Levels/CombatLevel.tscn`
- `Scenes/Campaign/CampaignLandingZone.tscn`
- `Scenes/World/Main.tscn`

## 🧠 Recomendaciones para mejorar el repo

### 1) Mejorar la identidad visual del README

- Mantener el estilo épico y cinematográfico.
- Añadir más imágenes reales del juego y menos texto denso.
- Usar un hero banner con una captura, art card o logo en portada.

### 2) Definir una ruta clara de arte

- `Arts/StoreImages` = branding y presentación
- `Assets/Art` = arte conceptual / producción
- `Resources` / `Data` = contenido y balance
- `Scenes` / `Scripts` = runtime y gameplay

### 3) Separar lo que es pitch de lo que es producto

Hay que mantener dos capas:

- una capa pública, elegante y accesible para GitHub / publisher
- otra capa técnica y de arquitectura para desarrollo

### 4) Dejar el Orquestador fuerte, pero limpio

Recomendación concreta:

- mantener `Orchestrator` como nodo controlador del ciclo global
- mover mucho comportamiento a sistemas especializados
- usar `EventBus` para comunicaciones, no lógicas ocultas

## 📌 Qué haría yo en este repo

Si yo tuviera que llevarlo al siguiente nivel, haría esto:

1. Preparar una portada de GitHub con logo + art card.
2. Añadir una sección de "Screenshots / key moments" con imágenes reales del juego.
3. Reforzar la narrativa con una cartela de lore y una pequeña guía de gameplay.
4. Mantener el Orquestador central, pero con responsabilidades muy acotadas.
5. Dejar la carpeta de referencias visuales más ordenada para futuras entregas (art, key art, UI, promos).

## 📎 Resumen

`CONVERGENCE: MIRROR 2051` ya tiene una base sólida: identidad estética, sistemas técnicos, narrativa, gameplay y estructura modular. Lo que más le falta para venderse bien en GitHub es una presentación visual más fuerte y un README que combine narrativa + claridad técnica + atractivo comercial.

El proyecto tiene potencial para lucir muy bien si se logra:

- una portada narrativa
- más arte público
- mejor estructura de documentación
- un Orchestrador con responsabilidad clara y no excesiva

---

Hecho para dejar el repositorio más presentable, más legible y más listo para compartir.

## ✅ Reporte final

- Archivos tocados: `README.md`
- Líneas cambiadas: reemplazo completo del contenido del README
- Pruebas ejecutadas: no se ejecutaron pruebas, porque es un cambio de documentación únicamente
- Resultado: OK (solo documentación)
- Bloqueos: ninguno; se usaron activos reales existentes del repositorio

Si quieres, en el siguiente paso puedo hacer una segunda pasada aún más "AAA pitch" con:

- versión más cinematográfica
- versión más técnica
- versión para Steam / itch.io / publisher
- versión con badges, screenshots y un banner premium

Y si querés, también puedo dejarte una versión totalmente lista para `README.md` con estilo de juego triple-A, sin perder la base real del proyecto.
