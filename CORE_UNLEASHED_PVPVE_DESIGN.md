# Núcleo A.E.G.I.S., Unleashed y PvPvE

**Canon:** Convergence: Mirror, 2051.  
**Participantes:** 16 en total, incluido el anfitrión cuando juega.  
**Estado:** diseño aprobado; el estado de implementación verificable se resume al final.

## Reglas de diseño

- Extender los sistemas actuales; no duplicar el controlador A.E.G.I.S., la red,
  el director PvPvE, el sistema de mutágenos ni los efectos visuales.
- La autoridad de PvPvE pertenece al host. Los clientes solicitan acciones; no
  publican estadísticas ni temporizadores como estado aceptado.
- Cada ventaja tiene un contrapeso. Exodia es adaptable, no superior en todo;
  Omnios es progresión de endgame y Dark Aeon es especialización/prestigio, no
  una mejora universal.
- El jugador conserva cuatro conceptos separados: arquetipo A.E.G.I.S., perfil
  pasivo del Core, habilidad activa EVE de `MutagenSystem` y ventana temporal
  Unleashed.

## Evento Cero y brechas

En 2051, la Coalición Internacional prueba el Motor FQuantum en el CERN de
Ginebra. Un fallo crítico rasga el Velo; el primer eco dimensional dice **“I
see you”**. La versión de una célula rebelde y un misil atómico se conserva solo
como `[DEPRECATED]` en [LORE.md](./LORE.md).

| Brecha | Jinete dominante canónico |
|---|---|
| Geneva (CERN) | Reverso |
| Mariana Trench | Reaper |
| Amazon | Breeders |
| Alps | Nightmare |
| South Atlantic | Reaper |
| Himalayas | Nightmare |
| Sahara | Breeders |
| Siberia | Reaper |
| Andes | Breeders |
| Antarctica | Nightmare |

EVOLIS solo adapta encuentros cuando el modo lo habilita. La campaña mantiene
la tabla. La elección adaptativa se realiza una vez por encuentro con contexto
validado y semilla autoritativa; no usa geolocalización ni el reloj local.

## Siete sets y ranuras

Los sets son Exodia, Nightmare, Breeders, Reaper, Reverso, Omnios y Dark Aeon.
Cada set contiene exactamente estas siete ranuras: Brazos, Torso, Piernas,
Core, Arma, Escudo y A.E.G.I.S. Unleashed. Los hitos de compatibilidad son 2/4/7
piezas. Unleashed es una habilidad activa, no una bonificación pasiva.

El Core admite siete perfiles: `BiologicalPilotMirror`, `AegisAiOverclock`,
`NightmareMutagen`, `BreedersMutagen`, `ReaperMutagen`, `ReversoMutagen` y
`OmniosMutagen`. Los dos valores de guardado antiguos mantienen su significado;
las cinco habilidades activas EVE existentes siguen a cargo de `MutagenSystem`.

## A.E.G.I.S. Unleashed

Valores iniciales configurables: **15 s de activación**, **45 s de cooldown** y
**20 EVE de coste**. La duración y el enfriamiento usan tiempo de simulación.
No se permite activar fuera de combate, duplicar modos ni reactivar durante el
cooldown.

- **Mecánico:** daño recibido ×0,8 y movilidad ×0,9 durante la activación.
- **Metal & Flesh:** daño recibido ×1,1 y movilidad ×1,1 durante la activación.

Estos son valores iniciales acotados, no una afirmación de balance competitiva.
No conceden invulnerabilidad ni multiplicadores globales de daño. Pausa detiene
el reloj del árbol. La integración debe resolver muerte, desconexión y cambio de
escena sin conservar efectos inválidos; PvPvE requiere estado aceptado y
temporizado por el host.

## Zonas, contención y transición

`ZoneManager` calcula niveles Safe, Low, Medium, High y PrimaryBreach con
entradas finitas y límites de eficiencia/glitch. `BreachContainmentManager`
usa la tabla canónica, permite un encuentro activo y persiste brechas resueltas
en `WorldStateLedger`. Solo se acepta la derrota del Jinete activo.

El Acto 2 queda disponible al contener las diez brechas y derrotar la Fusión
Perfecta de Omnios. Su inicio requiere confirmación explícita de la cinemática;
los registros duplicados no repiten la transición.

## Formato PvPvE

Cuatro equipos de cuatro personas (máximo quince clientes remotos más el host
jugador). La asignación de equipo y los eventos del modo permanecen en los
sistemas existentes. Una desconexión no añade muertes artificiales; debe
registrarse una sola vez. Las reglas de fase final y encogimiento pertenecen al
director de partida.

## Estado de verificación en este cambio

El código define los siete sets/ranuras, perfiles, efectos iniciales de
Unleashed, zonas, brechas, contención/transición y el límite de participantes.
El controlador A.E.G.I.S. compone Core, personalización y Unleashed; el modelo
de progreso almacena perfiles, módulos desbloqueados y piezas equipadas. Los
runners incluyen verificaciones puntuales para esos contratos y la salida sin
penalización ficticia. Los hitos 2/4/7 se calculan, pero todavía no aplican
bonificaciones de conjunto; tampoco se han definido condiciones de adquisición
para Omnios y Dark Aeon, por lo que no se inventan requisitos de desbloqueo.

No se considera verificada la sincronización de loadout/Unleashed entre
procesos, el join tardío/reconexión de esos estados ni el balance de los
modificadores. Los managers de brecha/transición tampoco están conectados aún
a una escena de campaña ni a la señal de derrota de Omnios; requieren esos
enlaces para activar la progresión en una partida real. Se requiere ejecutar
Godot y una partida de integración con host y al menos dos clientes para cerrar
esos criterios; el entorno de esta entrega no dispone de un ejecutable Godot.
