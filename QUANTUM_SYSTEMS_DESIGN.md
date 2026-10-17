# T.C.R.E.I. v19.1 — Quantum Science Systems
## Especificación técnica y de juego para Convergence: Mirror

**Estado:** contratos de diseño con primera tajada implementada y aún pendiente
de validación dentro del motor; no es una afirmación de balance final.
**Canon:** subordinado a `LORE.md` y a `CONVERGENCE_CREATIVE_DIRECTION.md`.
**Alcance:** seis ideas del borrador v19.0, evaluación científica, contratos,
integración, riesgos y criterios de aceptación. No fija balance final.

## 1. Decisión de diseño

No implementar seis nodos aislados con valores arbitrarios. Primero integrar
conceptos donde ya existen sus puntos naturales:

1. **MHD Shield** como defensa de A.E.G.I.S., usando su recurso de energía y su
   ruta actual de daño.
2. **Hydrodynamic Movement** solo cuando haya una superficie/volumen de fluido
   jugable que lo necesite; el `FluidSwarmController` actual controla
   presentación de enjambres y no representa un medio físico.
3. **Negentropy/STF** como evolución o presentación de la solidificación ya
   presente en mitigación/equipo, no como segundo sistema de daño duplicado.
4. **Klein Breach** solo con una necesidad de nivel/teletransporte definida y
   pares de puntos de llegada validados.
5. **Antimatter Engine** y **Zero-Point Energy** requieren una economía de
   energía y una fantasía de piloto aprobadas. No se convierten en energía
   gratuita ni se añaden como barras sin un consumidor de gameplay.

Cada tajada vertical se implementa, prueba y revisa antes de habilitar la
siguiente. Los nombres, fórmulas y valores de este documento son una base de
diseño, no parámetros de balance aprobados.

## 2. Ciencia, canon y ficción jugable

Las ecuaciones pueden motivar metáforas, pero no prueban que la mecánica
resultante sea posible. `FQuantum`, el Velo, la STF y las brechas de este juego
son elementos de ciencia ficción según el canon.

| Concepto | Hecho/fórmula que puede inspirar | Límite científico | Traducción segura a juego |
|---|---|---|---|
| Arrastre | Para un cuerpo en flujo, una aproximación es `F_d = 1/2 ρ C_d A |v_rel| v_rel`; la fuerza se opone a la velocidad relativa. | La ecuación da fuerza, no una reducción directa de velocidad. Coeficientes dependen del régimen, forma y medio. | Calcular aceleración `a = F/m` y actualizar velocidad en física; o usar una curva de velocidad adimensional claramente declarada como arcade. |
| Aniquilación materia-antimateria | La energía total disponible tiene como límite superior la masa total aniquilada por `E = m c²`. | Requiere materia y antimateria; la energía se libera en productos de aniquilación, que deben capturarse/convertirse. La eficiencia útil no es automáticamente 100%. | Usar unidades de juego y conversión acotada; explicitar suministro, eficiencia, disipación, contención y riesgo. No colocar `9e10` como energía por unidad sin definir la unidad de masa. |
| Presión magnética/MHD | En un campo magnético simple, la escala de presión es `B²/(2 μ₀)`. | La presión magnética no es un escudo universal. La interacción con plasma y proyectiles depende de geometría, material, carga, energía y configuración del campo. | Tratarlo como defensa con canales de daño explícitos y consumo energético; la absorción frente a cada canal es una regla de ficción testeable. |
| Negentropía | La entropía puede disminuir localmente en un sistema abierto si se exporta entropía/energía al entorno. | La entropía no se elimina gratis; `ΔS < 0` aislado no describe un proceso completo. | Presentar STF como estabilización/solidificación ficticia con coste, ventana o calor/estrés acumulado, no como reducción universal de daño gratuita. |
| Energía de punto cero | Un oscilador cuántico idealizado tiene energía fundamental `E₀ = 1/2 ℏω`. | Esa energía de vacío no constituye por sí sola una fuente práctica, ilimitada y extraíble. | Si se usa como recurso ficticio, definir capacidad, tasa de conversión, consumidores y estados de seguridad. El recurso del juego no se etiqueta como extracción física real. |
| Klein/espacio compacto | La relación relativista es `E² = (pc)² + (mc²)²`. Una botella de Klein es una superficie topológica no orientable. | La relación energía-momento no describe portales; “espacio de Klein” tampoco implica transporte instantáneo entre posiciones. | Presentar el portal como anomalía del Velo. Usar anclas emparejadas, destino aprobado, navegación/collision query y autorización del host. |

## 3. Contratos de implementación

### 3.1 Movimiento hidrodinámico

**Integración propuesta:** capa de movimiento existente y datos explícitos del
medio. No añadir una segunda implementación general de movimiento.

- Entradas: densidad del medio, velocidad relativa al flujo, área/proxy de
  silueta, coeficiente de arrastre y masa efectiva; todas finitas y dentro de
  rangos definidos.
- Fuerza vectorial: se opone a `v_rel`; velocidad cero produce fuerza cero.
- Aplicación: usar `delta` de física, unidades consistentes y límites de
  velocidad/aceleración del movimiento existente.
- El control terrestre actual no recibe penalización hasta que una escena
  identifique de forma autoritativa una región de fluido.
- Preferir curvas ajustables en juego a simular resistencia de agua en aire
  por una constante global.

**Pruebas:** medio sin flujo no altera el movimiento; flujo alineado/favorable
reduce o invierte el arrastre de forma correcta; fuerza siempre finita y
opuesta al movimiento relativo; escala con densidad/área; delta y masa
inválidos se rechazan; salida determinista para iguales entradas.

### 3.2 Motor de antimateria

**Integración propuesta:** solo después de definir energía compartida,
consumidores y estado de seguridad. No sustituir automáticamente la energía de
A.E.G.I.S. ni atribuir `E = mc²` al Motor FQuantum como hecho del canon.

- Separar cantidad de combustible, energía de juego y calor/estrés de
  contención; no mezclar kilogramos, joules y “unidades” sin conversión
  documentada.
- Una operación de generación debe ser transaccional: validar combustible,
  calcular resultado finito, consumir exactamente lo aceptado y devolver
  explícitamente energía producida.
- `Refuel` y consumo rechazan valores negativos, NaN e infinito y limitan el
  combustible a su capacidad.
- La sobrecarga usa estados con histéresis (umbral de entrada y salida distintos)
  para que el sistema no parpadee en el umbral.
- Sobrecarga no mata ni explota al jugador por una señal cosmética; necesita
  advertencia, ventana de respuesta, contramedida y consecuencia aprobadas.
- La lógica de combate corre con tiempo de simulación. En PvPvE, el host valida
  consumo, generación y consecuencias.

**Pruebas:** inicialización una sola vez; conversión exacta en unidades del
juego; consumo insuficiente no cambia estado; recarga limitada; umbrales
estables; desconexión, pausa y muerte no duplican combustible ni energía.

### 3.3 Escudo MHD

**Integración propuesta:** componente/composición de A.E.G.I.S. que interviene
en `ApplyDamage`, junto a Core y Unleashed. La energía disponible debe
consumirse realmente; una variable de entrada sin efecto económico es un
exploit.

- Definir canales absorbidos, porción absorbible, integridad del emisor, coste
  por unidad de daño absorbido, recarga y cooldown.
- Resolver cada impacto una sola vez en este orden documentado:
  entrada validada → modificadores defensivos existentes → escudo → HP →
  señales de daño/derrota.
- Si la energía no alcanza para absorber el impacto completo, decidir de forma
  explícita si absorbe parcialmente lo pagable o si el escudo no intercepta ese
  impacto. No consumir energía ni integridad por un impacto que el escudo no
  absorbe.
- Nunca conceder invulnerabilidad accidental por sobrecarga, HP cero,
  Unleashed o señal/evento perdido. Definir qué ocurre al romperse el escudo.
- Exponer cambios de estado a UI/audio desde el punto de integración existente,
  evitando que señales reingresen al cálculo de daño.

**Pruebas:** escudo apagado; absorción parcial y total; energía exacta/insuficiente;
daño excedente a HP; canal no absorbible; daño cero; entradas no finitas;
repetición de impacto; combinación con perfil Core/Unleashed; derrota una sola
vez.

### 3.4 STF / solidificación

**Integración propuesta:** consolidar con `EquipmentItem.TryActivateStf` y
`CombatMitigationEngine`; elegir un propietario para duración, threshold,
mitigación y señales.

- Aclarar si el umbral mide salud restante (como la implementación actual) o
  acumulación de entropía; no reutilizar una variable con ambos significados.
- Definir si la armadura acumula estrés o si es un proc temporal de una sola
  activación. La reactivación y recuperación deben tener estado explícito.
- Evitar mitigar un mismo golpe dos veces con STF y MHD.
- VFX/audio muestran estado y tiempo restante desde valores reales; el
  componente de presentación no decide mitigación.

**Pruebas:** cruce descendente del umbral; curación/rearme; duración exacta;
daño físico y no físico; un único propietario de mitigación; cambio de equipo y
carga de progreso.

### 3.5 Energía de punto cero

**Integración propuesta:** evaluar como vocabulario/efecto del Velo primero.
Solo crear recurso si hay al menos dos consumidores jugables y decisiones de
asignación que lo hagan significativo.

- Evitar un `_Process` que vuelva a llenar a capacidad en cuanto el recurso cae
  por debajo de un umbral; fijar claramente coste, regeneración, disipación y
  estados.
- Usar estados de riesgo con histéresis y salida de riesgo definida. Estar
  sobre un umbral de energía no debe significar automáticamente “colapso”.
- `GetEnergyPercentage` requiere capacidad positiva y devuelve valor acotado.
- Los recursos persistidos y replicados deben tener autoridad y serialización
  consistentes con la partida.

**Pruebas:** inicio en cada estado; consumo cero/exacto/superior al saldo;
regeneración limitada; pausa; umbral de entrada/salida; capacidad inválida;
ejecución repetida no duplica señales.

### 3.6 Brecha de Klein

**Integración propuesta:** extensión de la mecánica de brechas del mundo si el
nivel requiere transporte, no un generador de coordenadas aleatorias.

- Representar entrada/salida como anclas emparejadas, con dueño/ID, estado,
  duración y modo de cierre.
- Antes de mover un cuerpo, validar origen, destino, espacio libre, suelo,
  colisión, equipo permitido y elegibilidad del actor.
- Mantener orientación/velocidad según una regla definida (conservar,
  transformar o reiniciar) para no lanzar al jugador ni incrustarlo en paredes.
- Definir un solo callback por apertura; una reapertura invalida/cancela la
  expiración anterior. No dejar timers de pared en lógica de simulación.
- El host valida teletransporte, cooldown y uso de recursos; prevenir loops de
  entrada/salida y telefrag.
- Señales de apertura/cierre son notificaciones, no prueba de que el actor
  llegó al destino.

**Pruebas:** destino obstruido; anclas inválidas; salida fuera de mundo;
caducidad y reapertura; uso simultáneo; cambio de escena; pausa; red cliente no
autoritativo; entrada y salida repetidas.

## 4. Orden de trabajo recomendado

1. **Aprobar fantasía del escudo** y decidir los canales de daño/consumo; es la
   idea con una integración existente más concreta.
2. **Consolidar STF** antes de añadir cualquier otra mitigación para evitar
   doble aplicación y estados contradictorios.
3. **Prototipar brecha emparejada** en una escena de prueba solo si una misión
   concreta la necesita; no habilitar teletransporte aleatorio.
4. **Probar movimiento en fluido** cuando exista bioma, cuerpo y control que
   hagan que el arrastre mejore decisiones del jugador.
5. **Definir economía de energía** para antimateria/ZPE conjuntamente; no
   añadir dos barras redundantes.
6. Medir rendimiento, lectura visual, telemetría de pruebas y balance de cada
   sistema antes de integrarlo en campaña o PvPvE.

## 5. Gate de producción

Una mecánica queda lista para producción solo cuando:

- tiene dueño de estado e integración con los sistemas existentes;
- sus unidades, límites, costes, tiempo de simulación y autoridad de red están
  documentados;
- sus transiciones y casos de borde están probados, incluyendo persistencia si
  aplica;
- comunica activación, coste, fallo, recuperación y disponibilidad;
- tiene una contramedida y no crea invulnerabilidad o recursos infinitos;
- el prototipo puede jugarse y medirse en una escena real;
- los parámetros de balance provienen de playtests registrados y aprobación
  explícita, no de una ecuación física sacada de contexto.

## 6. Correcciones explícitas al borrador v19.0

- No restar una fuerza directamente a una velocidad ni afirmar que densidad
  `1.0` representa simultáneamente aire y agua.
- No usar `9e10` como energía por unidad sin declarar masa/unidad, eficiencia y
  conversión al recurso jugable.
- No llamar escudo funcional a un cálculo que recibe energía disponible pero
  no la consume ni entrega un saldo actualizado.
- No iniciar STF en estado no solidificado con la condición invertida; el
  threshold debe tener una semántica única y transición verificable.
- No marcar colapso ZPE al estar por encima de un porcentaje alto si la
  inicialización ya comienza sobre ese porcentaje; definir umbrales de entrada
  y salida y una razón de juego.
- No cerrar portales mediante múltiples timers solapados ni escoger destinos
  aleatorios que pueden quedar en geometría sólida.
- No afirmar que `E = √(p²c² + m²c⁴)` describe una brecha de Klein. Esa es una
  relación energía-momento relativista y no especifica una topología ni un
  portal.
- No declarar los seis sistemas “integrados” solo porque sus clases compilen.
  La integración requiere gameplay, UI/feedback, autoridad, persistencia y
  pruebas correspondientes.

## 7. Estado de implementación de la primera tajada

La rama ahora incluye:

- `HydrodynamicMovementSystem`: fuerza de arrastre vectorial y movimiento
  controlado con thrust limitado. A.E.G.I.S. lo usa solo si el componente está
  configurado con densidad positiva; el valor predeterminado cero conserva la
  locomoción existente.
- `AntimatterEngineSystem`: reserva finita en gramos, conversión en unidades de
  energía del juego y consumo limitado por la capacidad restante de A.E.G.I.S.
  La escala adopta 1 unidad de juego = 10^12 J; un gramo de antimateria con un
  gramo de materia tiene un límite ideal de aproximadamente 179.75 unidades.
  Es una normalización ficticia, no una promesa de eficiencia de ingeniería.
  El tanque comienza vacío; A.E.G.I.S. expone una llamada explícita de recarga
  y generación.
- `MHDShieldSystem`: absorción parcial gobernada simultáneamente por integridad
  y energía; integrado en el punto de daño de A.E.G.I.S. El escudo empieza
  apagado y debe activarse explícitamente.
- `NegentropySTFSystem`: estado de activación/expiración extraído y reutilizado
  por `EquipmentItem`; `CombatMitigationEngine` conserva la autoridad de aplicar
  la mitigación, sin crear una segunda capa independiente de STF.
- `ZeroPointEnergySystem`: fuente opcional que genera energía limitada por
  delta y capacidad. A.E.G.I.S. la consulta en física, pero el recurso empieza
  deshabilitado y con tasa cero. No implementa extracción física del vacío ni
  una mecánica de colapso sin diseño aprobado.
- `KleinSpaceBreachSystem`: anclas emparejadas, expiración con tiempo de física
  y consulta de colisión para el volumen de llegada. Solo el host puede abrir,
  cerrar o usar el portal en una partida de red; hace falta integrar la
  replicación antes de usarlo en un modo multijugador completo.

`Tests/QuantumSystemsTestRunner.tscn` cubre contratos y regresiones de los seis
conceptos, incluida una llegada obstruida. El build de C# valida compilación,
pero **no** valida que las consultas físicas, las escenas, la integración
visual/sonora ni la replicación se comporten correctamente en ejecución. Las
tasas, costes y acceso a estos prototipos continúan sin balance aprobado.
