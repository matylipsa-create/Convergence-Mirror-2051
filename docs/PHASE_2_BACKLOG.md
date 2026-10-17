# Fase 2 — Backlog de integración

Estos sistemas quedan fuera de v22 hasta que existan contratos de gameplay y
fuentes de datos autoritativas. No se agregan stubs ni se duplican los sistemas
que ya están en el proyecto.

1. **Cinemáticas:** `SceneTransitionManager` realiza transiciones, pero no
   expone eventos de inicio o finalización. Definir esos eventos y el contrato
   de reproducción de cinemáticas antes de crear un director.
2. **Loot:** `EventBus` notifica drops, pero no hay un `InventorySystem`
   autoritativo que reciba y persista los objetos.
3. **Misiones secundarias:** falta un `QuestTracker` y una superficie de UI
   para mostrar, actualizar y completar objetivos.
4. **Logros:** falta una UI y un contrato de persistencia de logros que defina
   IDs, desbloqueos y recuperación de partidas.
5. **Fases de jefes:** faltan reglas aprobadas de umbrales, ataques y efectos
   por jefe; no existe el `BossConfig.json` mencionado en el borrador.
6. **Karma:** `MoralNodeSystem` gestiona veto de fuego amigo y adrenalina, pero
   no calcula Karma. `TotalKarma` ya se puede persistir cuando una fuente
   autoritativa esté definida.
7. **Progreso del Acto 1:** `BreachContainmentManager` expone el conteo de
   brechas y señales de contención; aún falta definir cómo se agregan y
   persisten las derrotas de Jinetes junto con el estado del acto.
8. **Oleadas Uber de jinetes:** la clasificación de Wave 250 existe, pero falta
   un flujo de aparición que conecte esa clasificación con un encuentro real
   de Jinete y su ciclo de vida.
9. **Audio de eventos:** v22 conecta la intensidad por salud y recibe los
   gambits existentes. Hace falta definir cues/moods dedicados y restauración
   de contexto para Jinete y A.E.G.I.S. Unleashed.
