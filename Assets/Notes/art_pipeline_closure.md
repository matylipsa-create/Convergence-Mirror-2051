# Notas de cierre de arte

## Pipeline 128x128

Criterios para normalizar (solo en el cierre de arte; sin conversion masiva en este pase):

- Tamaño cuadrado exacto: 128x128.
- Formato destino: PNG (para raster) o SVG (para vectoriales).
- Unicamente para assets raster que se consumen como texturas de sprite/tile.

Reuso directo (sin conversion):

- SVG (vectoriales): `Assets/Materials/Vector`, `Assets/Models/*/Vector`, `Assets/Models/Imputs/**/Vector`, `res://icon.svg`.
- Referencias existentes bajo `Assets/References/` (Blueprints, Bosses, Enemies, Environment, Mechas, UI).
- Cualquier sprite que ya tenga 128x128.

Exclusiones:

- `addons/` y `Assets/_deprecated/` quedan fuera del esquema de cierre.

## Migraciones SQLite (borrador; no implementado)

La persistencia actual usa JSON: `SaveManager` guarda `GameSaveData` por slot y aplica `SaveSchema`; `PlayerProgressStore` guarda `player_progress.json`; `PathSystem` guarda `path_progress.json`; `BreachEventManager` guarda estado de texto. No se encontro un binding ni una dependencia SQLite. Este borrador no cambia esos formatos ni migra datos existentes.

El registro SQLite propuesto es independiente de `SaveSchema.Current`: sus versiones son enteros monotonicos, no versiones semanticas del JSON.

```sql
CREATE TABLE IF NOT EXISTS schema_migrations (
    version INTEGER PRIMARY KEY CHECK (version > 0),
    name TEXT NOT NULL,
    applied_at_utc TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);
```

Contrato minimo para una futura implementacion:

- Ejecutar migraciones solo al iniciar/preparar almacenamiento o en una operacion explicita, nunca en `_Process`/`_PhysicsProcess`.
- En una sola conexion, aplicar cada migracion pendiente y registrar su version dentro de la misma transaccion; confirmar al completar y hacer rollback propagando el error si falla.
- Rechazar versiones ya aplicadas que la aplicacion no reconoce; no borrar ni reinicializar datos como fallback.
- Mantener cambios aditivos y forward-only; respaldar la base antes de una migracion que pueda afectar datos.
- No implementar el runner hasta elegir y autorizar un binding SQLite compatible con Godot y definir que datos actuales se migraran.
