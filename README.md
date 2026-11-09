# CONVERGENCE: MIRROR 2051

> "No somos máquinas. Somos evolución."

**Estado:** Pre-Alpha; vertical slice de Horda en desarrollo.<br>
**Motor:** Godot 4.7.2 .NET, C# y .NET 8.<br>
**Género:** acción y supervivencia de mechas con horror cósmico y progresión de loot.

## El juego

Pilota un AEGIS en un mundo fracturado por brechas temporales. Combate, adapta tu build y sobrevive a las amenazas del Velo. El objetivo inmediato del proyecto es convertir el modo Horda en un vertical slice jugable, coherente y medible.

## Sistemas presentes en el repositorio

- **Horda:** 20 oleadas base (50/60/80/100; la 20 termina con 30 hostiles y un Coloso), escuadrón, mutadores, recompensas y una decisión de extracción con cinco oleadas de riesgo.
- **Rendimiento de Horda:** el director reduce en 20% el objetivo de spawn cuando los FPS medidos caen bajo 60. No garantiza 120 FPS; hace falta medir en el hardware y configuración de lanzamiento.
- **Hub y progresión:** tablero de tres contratos diarios, acceso al simulador de tiro, XP, crafting y logros.
- **Duelo de práctica:** el modo PvPvE genera jugador y bot en modo offline; conserva el PvP existente cuando hay una sesión de red activa.
- **Eventos de Brecha:** un Coloso combatible aparece en el Hub cada 30 minutos; el calendario persiste entre sesiones y la victoria registra una recompensa permanente.
- **Game feel:** temblor de cámara al disparar y aterrizar, y transformación AEGIS con entrada y retracción animadas.
- **Visuales:** shaders toon, renderer Point Cloud basado en `MultiMesh` y un renderer procedural tipo Bernini.
- **Campaña:** hay datos para 20 misiones; los nodos ahora llevan directamente a la zona de despliegue, pero la jugabilidad de principio a fin sigue pendiente de validar.
- **Red:** existe infraestructura P2P con ENet; no se considera todavía una experiencia lista para lanzamiento.

La presencia de estos sistemas en el código no implica que todo el contenido esté terminado o validado en juego.

## En desarrollo

1. Cerrar y probar un recorrido completo de Horda: preparación, combate, recompensas, extracción y regreso al hub.
2. Reemplazar los placeholders por modelos, animaciones, escenarios, VFX y audio finales.
3. Medir rendimiento en hardware objetivo con 100, 200 y 300 enemigos. No se garantiza un objetivo de FPS hasta tener resultados reproducibles.
4. Completar pruebas de integración, guardado, estabilidad y balance.
5. Conectar y validar las misiones de campaña si forman parte del alcance de la versión 1.0.
6. Decidir el alcance del multijugador y completar pruebas de sesiones reales antes de anunciarlo como función de lanzamiento.

## Pruebas

Abre `Tests/PerformanceTest.tscn` en Godot .NET para medir el estrés de Horda en escalones de 100, 200 y 300 enemigos. Los resultados dependen del equipo, el driver, la resolución y la configuración gráfica; una ejecución headless no representa el rendimiento de la GPU.

Para medir FPS en una ventana visible, abre `Tests/FpsTestRunner.tscn` y ejecuta la escena con **F6**. El runner muestra y registra los FPS una vez por segundo; usa los botones para cambiar entre 50, 100 y 200 enemigos. Estos valores son mediciones de la máquina que ejecuta Godot, no cifras de rendimiento garantizadas.

Para compilar el proyecto:

```powershell
dotnet build ConquerOfDarkness.csproj --configuration Debug --warnaserror
```

## Stack y estructura

- Godot 4.7.2 .NET / C# / .NET 8.
- `Scenes/`: escenas de juego, modos, mundo, UI y red.
- `Scripts/`: gameplay, sistemas, progresión, visuales y herramientas.
- `Data/`: configuración, campaña, enemigos, items y progresión.
- `Assets/`: recursos de arte, modelos, audio y VFX.

## Licencia

Este proyecto usa la licencia MIT. Consulta [LICENSE](./LICENSE) para sus términos.
