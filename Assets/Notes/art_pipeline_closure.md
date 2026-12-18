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

## Migraciones SQL (borrador, fuera del hot loop)

Filosofia: el juego consume datos en memoria (hot loop sin I/O); el acceso a datos es batch y fuera del frame.

Tablas:

- `schema_migrations(version` PK)
- `entities(id` PK)
- `entity_attributes(entity_id, key)` PK compuesta
- `entity_links(entity_id, target_id)` PK compuesta

Claves: PK `id`; PK compuesta para atributos y links; FKs obligatorias.

Migraciones: versionadas, aditivas, reversibles por pasos; sin cambios destructivos en una misma version.
