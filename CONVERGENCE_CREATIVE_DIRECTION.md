# T.C.R.E.I. v18.2 — Convergence: Mirror
## Dirección creativa, diseño de juego y brief de producción

Este documento reemplaza el brief v18.1 como guía de dirección y ejecución.
No declara sistemas terminados, no aprueba balance por sí solo y no autoriza
crear assets, añadir dependencias, cambiar el canon, publicar ramas ni hacer
commits automáticos.

Las propuestas de sistemas cuánticos, sus límites de ciencia ficción y gates
de integración se detallan en [QUANTUM_SYSTEMS_DESIGN.md](./QUANTUM_SYSTEMS_DESIGN.md).

## 1. Visión del producto

**Promesa al jugador:** sobrevivir a una catástrofe de ciencia ficción militar
pilotando una máquina poderosa pero vulnerable; leer amenazas con claridad,
tomar decisiones que importan y descubrir la historia en los restos de un
mundo que intenta reorganizarse.

**Identidad:** horror de escala cósmica, combate legible de mechas y humanidad
bajo presión. El tono es adulto por sus dilemas, pérdidas y consecuencias, no
por violencia gratuita ni por imitar la estética de otra obra.

**Pilares de decisión**

1. **Legibilidad antes que ruido.** Silueta, animación, sonido y respuesta
   distinguen amenaza, oportunidad y daño incluso durante efectos intensos.
2. **Decisiones con coste y contexto.** Las opciones revelan prioridades en
   conflicto; sus resultados se muestran en el mundo y no solo en una cifra.
3. **Dominio, no inflación.** La progresión amplía estrategias y expresión del
   jugador; evita escalar números sin límite o invalidar equipo anterior.
4. **Misterio con evidencia.** El mundo sugiere explicaciones y luego las
   contrasta; la ambigüedad no sustituye objetivos o reglas comprensibles.
5. **Una identidad propia.** Cada referencia inspira una práctica de diseño,
   nunca un calco de personajes, escenas, interfaz, música o lenguaje visual.

## 2. Canon y límites de continuidad

- El canon activo es **Convergence: Mirror, 2051**: el fallo del Motor
  FQuantum probado por la Coalición Internacional en el CERN abre el Velo.
- Se conservan los tres actos y las diez brechas canónicas de `LORE.md`.
- El Acto 2 exige contener las diez brechas y derrotar la Fusión Perfecta de
  Omnios; la transición narrativa requiere confirmación explícita.
- La asignación canónica de jinetes por brecha no se reemplaza por encuentros
  adaptativos. EVOLIS solo adapta modos que lo habiliten.
- Se respetan los nombres, contratos y arquitectura actuales del repositorio.
  Antes de proponer un sistema, se buscan e inspeccionan sus implementaciones.
- El texto legado marcado `[DEPRECATED]` no vuelve al canon sin aprobación.
- El nombre del juego y los términos internos se normalizan según el uso real
  del repositorio; no se inventan nombres de clases, eventos o singletons.

## 3. Referentes: principios transferibles, no estilos para copiar

La selección es un conjunto curado para orientar el diseño, no un ranking
objetivo de empresas ni una afirmación de que una sola obra represente todo un
estudio.

| Referente | Principio que se estudia | Aplicación original | No trasladar |
|---|---|---|---|
| FromSoftware | Compromiso de acciones, lectura de patrones y relato ambiental | Ventanas de decisión, telegraph y pistas opcionales que recompensan observar | Siluetas, jefes, iconografía, interfaz o dificultad opaca calcadas |
| PlatinumGames | Respuesta inmediata, expresión mediante dominio y claridad de impactos | Control preciso y rutas de ejecución; cada cancelación o parry se valida con pruebas de lectura y balance | Combos, animaciones, personajes, música o presentación de una obra concreta |
| Arkane Studios | Espacios sistémicos y soluciones que emergen de reglas legibles | Encuentros con rutas y herramientas alternativas cuando el nivel las soporte | Copiar layouts, poderes, ficción, interfaz diegética o estética steampunk |
| Supergiant Games | Voz autoral, personajes reactivos e integración de progresión y narrativa | Reacciones breves con continuidad; una partida puede revelar contexto sin ser requisito para entender el objetivo | Voz, ilustración, paleta, composición musical o estructura de diálogo reconocibles |
| Remedy Entertainment | Motivos audiovisuales coherentes y extrañeza construida con contraste | Repetición con variación de señales del Velo; documentos y escenas apoyan, no reemplazan, la acción | Logos, encuadres, secuencias, música, tipografía o imaginería identificable |

**Prueba de originalidad:** cada propuesta inspirada debe nombrar el problema de
diseño que resuelve, la regla nueva de Convergence y cómo se distingue en
pantalla y juego. Si la justificación es “que se vea como [referencia]”, se
replantea.

## 4. Referencias históricas y tratamiento cultural

Las culturas no son paquetes de decoración ni equivalentes entre sí. Las
referencias siguientes son campos de investigación; no son asignaciones
automáticas de civilizaciones a jefes, biomas o grupos actuales.

| Referencia | Ejes para investigar | Simplificación que se evita |
|---|---|---|
| Roma antigua | Logística, infraestructura, vida urbana, ingeniería y variación histórica | Reducirla a legiones, águilas, SPQR o una fantasía de imperio |
| Japón feudal | Periodos y regiones concretos, oficios, materiales, composición y relación entre forma y función | Tratar siglos de historia como un único bushido o convertir todo en samuráis y katanas |
| Egipto antiguo | Continuidad dinástica, geografía del Nilo, arquitectura, tecnología y usos situados de símbolos | Usar dioses, ojo de Horus o geometría “sagrada” como decoración genérica de una entidad maligna |
| Mexica | Tenochtitlan, chinampas, alianzas, conocimiento, arte y contexto político-religioso | Reducir la cultura a sacrificio, sangre, jade, jaguares o templos |
| Sociedades nórdicas | Diferencias de región y época, navegación, comercio, vida cotidiana y fuentes materiales/textuales | Equiparar todas las sociedades con vikingos, runas, cuernos, Valhalla o hielo y fuego |

**Protocolo cultural**

- Identificar época, lugar y fuente antes de llevar una referencia a producción.
- Usar motivos en el contexto de comunidades, historia y geografía del mundo;
  no asignarlos por estereotipo ni por proximidad superficial.
- Separar símbolo religioso, uso histórico y ficción. No usar símbolos
  sagrados como atajo para “corrupción” o maldad.
- Registrar qué se tomó, por qué, qué se transformó y qué se descartó.
- Para contenido central o reconocible, solicitar lectura de personas con
  conocimiento pertinente cuando el alcance y el equipo lo permitan.
- Si la evidencia es incierta, reducir la afirmación y evitar presentar una
  invención como hecho histórico.

## 5. Dirección de arte por disciplina

### 5.1 Lenguaje visual

- Mantener el cel-shading adulto, ciencia ficción militar y anime como punto de
  partida; evolucionarlo desde el look-dev existente, no declararlo arte final.
- Conservar las guías base de `ART_PIPELINE.md`: carbón/gris para estructura,
  cian/verde técnico para información y ámbar/carmesí para riesgos. Validar
  contraste en el juego; color solo nunca comunica estado.
- Construir formas a partir de función: blindaje reparable, actuadores visibles,
  cables protegidos, desgaste localizado y piezas con lectura a distancia.
- Definir una gramática de siluetas para piloto, A.E.G.I.S., enemigos, brechas,
  objetivos y efectos. La silueta debe seguir siendo distinguible en escala de
  grises y con los efectos de combate activos.
- Usar tramas, contornos y materiales existentes con moderación y pruebas de
  rendimiento. No añadir un filtro global que perjudique HUD, legibilidad o
  accesibilidad.

### 5.2 Personajes, mechas y criaturas

- Cada diseño expresa función, procedencia y estado narrativo mediante
  proporción, material, movimiento y sonido; los adornos no sustituyen esa
  lectura.
- Cada Jinete tiene una idea de combate distinta, un motivo visual propio y una
  silueta que sobrevive a la distancia de cámara del juego.
- Las fases de un jefe cambian reglas o prioridades legibles, no solo salud,
  velocidad y cantidad de partículas. La cantidad de fases depende del
  encuentro y de su duración validada, no de una fórmula copiada.
- Definir estados de animación para anticipación, ejecución, recuperación,
  daño, derrota e interrupción; sincronizarlos con las ventanas reales del
  combate.
- Separar referencia visual de requisito de gameplay. Una máscara o arma no
  concede una mecánica sin tutorialización y contrajuego.

### 5.3 Entornos y dirección de nivel

- Cada brecha combina geografía reconocible, huella humana local y anomalía
  dimensional. La transformación debe tener causa narrativa y reglas de
  navegación.
- Diseñar espacios con orientación por landmarks, rutas legibles, cubiertas y
  líneas de visión deliberadas. Las rutas alternativas solo se anuncian como
  “sandbox” si el nivel realmente las ofrece y soporta.
- El arte ambiental comunica objetivo, peligro, salida y oportunidad mediante
  forma, luz, movimiento y audio; evitar depender de un único color o de texto
  pequeño.
- Mantener una jerarquía: silueta de navegación, composición de encuentro,
  detalle narrativo y decoración. La densidad no debe competir con proyectiles
  ni telegraphs.
- Usar arquitectura histórica con investigación contextual y mezcla motivada
  por la historia del lugar, no como collage global de símbolos.

### 5.4 Animación, cámara, VFX y feedback

- Todo ataque importante tiene anticipación, zona/objetivo legibles, impacto,
  recuperación y señal de fallo o bloqueo. Ajustar duración al control real.
- Reservar sacudida, aberración y flashes para eventos con prioridad; ofrecer
  opciones para reducir movimiento, destellos, ruido y persistencia de VFX.
- El VFX no oculta al jugador, el borde de la arena, objetivos ni telegraphs.
- La cámara prioriza orientación y seguimiento del objetivo; cortes y
  cinematografía no deben quitar control sin motivo y duración previstos.
- Definir presupuestos de partículas, luces, transparencias y actualizaciones
  por escena; medir en la plataforma objetivo antes de subir fidelidad.

### 5.5 Audio y música

- Diseñar jerarquía de mezcla: comunicación, telegraph, impacto, movimiento,
  ambiente y música. Un evento crítico conserva prioridad incluso en combate
  denso.
- La música adaptativa sigue estados de gameplay explícitos y reversibles; no
  inferir una fracción de vida de un valor cuya escala no esté documentada.
- Crear capas que cambien tensión, ritmo o instrumentación sin saltos de
  volumen; respetar opciones de mezcla, subtítulos y alternativa visual.
- Los motivos sonoros del Velo y de cada jefe tienen variación y función
  reconocibles, sin imitar melodías o diseño sonoro de los referentes.
- Suscripciones a eventos se liberan al salir de escena; pruebas verifican
  entrada, salida, pausa y transición para evitar capas duplicadas.

### 5.6 UI, UX y accesibilidad

- Priorizar estado del jugador, amenaza próxima, objetivo activo, recurso y
  resultado de interacción. Toda pantalla debe tener una pregunta principal.
- Aplicar tipografía, escala, contraste, zona segura, navegación con mando y
  teclado, reasignación de controles y localización desde el diseño.
- Añadir alternativas a señales de color/sonido: forma, etiqueta, patrón,
  vibración opcional o subtítulo de gameplay cuando corresponda.
- Explicar costes y consecuencias conocidas antes de decisiones irreversibles;
  no spoilear consecuencias que la ficción busca mantener ocultas.
- Validar HUD en resolución/relación de aspecto objetivo, combate real y modos
  de daltonismo; registrar cualquier excepción.

## 6. Diseño de juego y sistemas de progresión

### 6.1 Combate A.E.G.I.S.

- Auditar primero `AegisController`, controladores conectados, entradas,
  recursos, animaciones y reglas de daño. No crear un segundo controlador ni
  instanciar nodos a ciegas con `new`.
- Especificar por acción: inicio, compromiso, cancelaciones autorizadas,
  coste, ventana de defensa, recuperación, respuesta al impacto y contrajuego.
- Parry, dash, i-frames y combos son decisiones de balance, no valores
  implícitos en una referencia. No agregarlos hasta definir alcance, duración,
  coste y pruebas de explotación/latencia.
- Incluir lectura para primer uso y una vía de dominio avanzado sin volver
  obligatoria la ejecución perfecta.

### 6.2 Horda y encuentro de jefe

- Antes de corregir Wave 250, comprobar el código y reproducir el fallo. En el
  estado inspeccionado, `HordeModeExtensions.TryGetSpecialWaveEvent` ya trata
  250 y 1000 como eventos especiales antes de la regla de miniboss por decenas;
  no se afirma que exista un bug sin una regresión demostrable.
- Proteger los límites con pruebas para waves 0, 1, 10, 249, 250, 251, 1000 y
  el máximo permitido; comprobar identificador y ausencia de eventos fuera de
  rango. No reportar “74/74” sin ejecutar esa suite concreta.
- La dificultad endgame requiere un modelo aprobado: objetivo de duración,
  crecimiento de presión, techo/curva, composición de enemigos y descansos.
  No introducir `+1.5% cada 50` ni thresholds nuevos como hechos balanceados.
- Separar dificultad de agresividad y salud; cada escalado debe conservar
  ventanas de respuesta, lectura y posibilidad de recuperación.

### 6.3 Recompensas, encargos y actos

- Las recompensas usan el catálogo/progreso existente, identificadores
  validados, reglas de autoridad y persistencia. Un evento visual no es una
  concesión de loot.
- Recompensas, misiones, contención y logros deben ser idempotentes: repetir
  señal, cargar guardado o reconectar no duplica desbloqueos.
- Los encargos tienen estado serializable (no delegados `Func<bool>` como
  datos), condiciones verificables, objetivos comprensibles, fallo/abandono
  definido y recompensa conectada al sistema real.
- Progreso del Acto 1 deriva de registros canónicos; porcentaje limitado a
  `[0, 1]`, guardado compatible y puerta de Acto 2 exactamente según el canon.
- La Horda puede contar la historia y desbloquear opciones si se aprueba ese
  modo de progresión; no debe ser farmeo obligatorio para terminar la campaña.

### 6.4 Decisiones morales, logros y estadísticas

- Extender `MoralNodeSystem` existente; no añadir `MoralNodeSystemV2` paralelo
  ni reducir moral a un total opaco de karma.
- Cada decisión presenta contexto, opciones y consecuencias observables.
  Distinguir el veto humano ya existente de la valoración narrativa posterior.
- Los finales, si se implementan, se basan en decisiones persistidas y reglas
  explicables; los umbrales numéricos requieren diseño y pruebas aprobadas.
- Logros y estadísticas consumen hechos de gameplay validados, se guardan sin
  duplicación y definen comportamiento offline/PvPvE. No conceder progreso por
  mensajes de evento controlados por clientes.
- El tiempo de juego usa reloj/tiempo de simulación definido por el proyecto,
  documentando pausas y sesiones interrumpidas; no se inventa una métrica de
  “tiempo real” ambigua.

### 6.5 Dirección narrativa

- Mantener el Evento Cero, el eco “I see you”, AEGIS Prime y la progresión de
  tres actos según `LORE.md`; cualquier cambio de canon se propone por separado.
- La narrativa ambiental y la explícita se complementan. El jugador siempre
  entiende qué hacer aunque no encuentre todos los registros.
- Personajes, piloto, comunidades y enemigos conservan motivaciones propias;
  ninguna cultura histórica se usa como explicación automática de moralidad,
  barbarie o corrupción.
- Las decisiones repercuten en relaciones, recursos, rutas o estado de zonas
  según sistemas existentes; no prometer finales múltiples antes de
  implementarlos y probarlos.

## 7. Brief de ejecución para Copilot

Trabaja en fases pequeñas, con evidencia y sin afirmar funcionalidades que no
existen.

### Fase A — Auditoría

1. Leer `AGENTS.md`, `ARCHITECTURE.md`, `ART_PIPELINE.md`, `LORE.md` y los
   sistemas/tests relevantes.
2. Confirmar rama, estado del worktree y diffs existentes. No limpiar, revertir,
   incluir ni formatear cambios ajenos.
3. Mapear cada objetivo solicitado a una clase/API/evento/escena ya existente.
   Marcar “existe”, “parcial”, “ausente” o “no verificable”.
4. Ejecutar la prueba mínima pertinente si las herramientas están disponibles.
   Si no puede ejecutarse, reportar el bloqueo, no simular el resultado.

### Fase B — Diseño de una tajada vertical

1. Elegir un solo flujo completo con valor de jugador; preferir el problema
   reproducido de Horda si existe.
2. Escribir criterios de aceptación observables para gameplay, dirección
   artística, audio, UX, persistencia y accesibilidad que entren en ese flujo.
3. Revisar riesgos de balance, rendimiento, guardado/red y tratamiento
   cultural. Pedir decisión antes de fijar números de balance o cambios de
   canon no especificados.
4. No crear assets ni placeholders nuevos en esta fase.

### Fase C — Implementación y validación

1. Reutilizar la arquitectura y los namespaces reales; validar IDs, rangos,
   nodos y estado de escena. Usar `res://` para recursos.
2. Mantener autoridad del host en PvPvE y tiempo de simulación para reglas de
   juego. No confiar en mensajes de cliente para recompensas o estadísticas.
3. Añadir pruebas del comportamiento observable y de regresión. Ejecutar el
   build/tests más pequeños que cubran el cambio; luego ampliar si fallan.
4. Validar arte/UX en escenas reales y en condiciones de lectura, no solo con
   capturas o nodos aislados. Si no hay assets/plataforma, registrar la
   validación como pendiente.
5. Actualizar documentación del sistema que cambió. No tocar `addons/`,
   `campaign.json` ni `demo/` salvo que el usuario autorice explícitamente una
   excepción concreta.

### Fase D — Entrega

Reportar para cada fase:

- archivos tocados y motivo;
- comportamiento terminado frente a lo pendiente;
- pruebas ejecutadas y resultado real;
- bloqueos, decisiones necesarias y riesgos conocidos;
- evidencia visual/audio solo si se ejecutó en el motor.

No ejecutar `git add .`, no crear una serie predeterminada de commits, no hacer
push, abrir PR ni marcarlo listo para review sin autorización expresa. No
afirmar “AAA”, “100% completo” ni “aprobado” como resultado de una compilación.

## 8. Criterios de aceptación de la dirección

- Un jugador nuevo puede identificar objetivo, amenaza y oportunidad sin
  conocer las referencias externas.
- Las acciones de combate tienen anticipación y respuesta comprobables; el
  jugador puede distinguir un fallo propio de un problema de feedback.
- Cada motivo artístico, histórico o cultural tiene propósito documentado,
  contexto y versión original de Convergence.
- Progresión, moral, misiones, loot y logros resisten duplicados y cargas según
  el contrato de persistencia real.
- El audio y los VFX mejoran la lectura y tienen alternativas de accesibilidad.
- Los números de dificultad y recompensa están respaldados por pruebas o
  playtesting documentado; no son presentados como balanceados por intuición.
- El reporte diferencia con precisión código compilado, pruebas ejecutadas,
  revisión visual y validación de plataforma.
