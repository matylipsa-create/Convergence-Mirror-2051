# Directrices de Desarrollo para Godot 4 (C# y GDScript)

## ❌ Prohibiciones Estrictas (Sintaxis Obsoleta de Godot 3)

- **NO USAR** `export` a secas. Usar `[Export]` en C# o `@export` en GDScript.
- **NO USAR** `onready var`. Usar `[Export]` o `GetNode<T>()` en `_Ready()`.
- **NO USAR** `yield`. Usar `await` para asíncronas y corrutinas.
- **NO USAR** `connect("signal", obj, "func")`. Usar `node.SignalName += Callable`
  o `node.Connect(SignalName.Foo, Callable.From(...))`.

## 🛠️ Estándares del Proyecto

- Tipado estricto en GDScript: `-> void`, `: int`, `: float`, `: string`, `: Vector2`.
- `[Export]` con `private set` siempre que sea posible.
- Validar entradas en `_Ready()` (rutas, IDs, rangos).
- Sin `null` silencioso: usar `TryGet` + out, o `GetOrThrow`.
- Sin timers de pared en lógica de simulación.
- Sin singletons globales mutables nuevos.
- Cada archivo en su namespace correcto (`Sinerys.Combat`, `Sinerys.World`, etc.).

## 🚫 Prohibiciones Adicionales

- No introducir paquetes NuGet nuevos sin autorización.
- No modificar la firma pública de sistemas ya verificados.
- No crear assets (sprites, audio, modelos) en fases de estructura.
- No hardcodear rutas absolutas del filesystem. Usar `res://` siempre.

## ✅ Formato de Reporte

Al terminar cada fase, reportar:
- Archivos tocados (rutas).
- Líneas cambiadas.
- Pruebas ejecutadas + resultado (OK / FAIL).
- Bloqueos si los hay.
