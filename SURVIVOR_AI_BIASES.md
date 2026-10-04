# Survivor AI — perfiles y sesgos de enemigos

## Base de movimiento

`EnemyController` persigue al jugador encontrado en el grupo `Player` y usa la ruta `Player` de la escena actual como respaldo. Mantiene una velocidad horizontal, aplica gravedad desde la configuración de Godot y rota suavemente hacia el objetivo. El cálculo del movimiento no crea colecciones ni delegados por tick de física.

`StoppingDistance` y `SeparationDistance` se usan como radio mínimo de aproximación al objetivo. Evitan que el enemigo intente ocupar el centro exacto del jugador, pero **no** calculan separación entre enemigos ni garantizan un cerco; las unidades pueden superponerse entre sí. Para evitar apilamiento real, se debe añadir steering de separación (por ejemplo, vecinos cercanos mediante una grilla espacial) o navegación/avoidance con límites de población.

## Sesgos para futuras tipologías

- **Percepción con inercia:** actualizar el objetivo cada intervalo configurable y mantener el último objetivo válido entre actualizaciones. El temporizador debe ser por enemigo o gestionado por un sistema centralizado si hay grandes poblaciones.
- **Velocidad por arquetipo:** exponer valores en recursos de configuración compartidos para caminantes, ágiles y otros tipos; evitar crear recursos por frame.
- **Cohesión y espaciamiento:** añadir separación lateral entre vecinos sin modificar `StoppingDistance`. Para muchos enemigos, evitar comparar todos contra todos (O(n²)); usar una grilla espacial o una solución de avoidance con presupuestos medidos.
- **Flanqueo:** los enemigos ágiles pueden elegir offsets laterales respecto al vector jugador-enemigo; actualizar esa elección con baja frecuencia y evitar cambiar de lado continuamente.

## Escena y arte

`Scenes/Enemies/Enemy.tscn` contiene una cápsula física y un `AnimatedSprite3D` orientado como billboard. El recurso de animación empieza vacío intencionadamente: `Assets/Enemies/enemy_anim.png` no está incluido en el proyecto. Importa el spritesheet, configura sus frames en un recurso `SpriteFrames` y asígnalo al nodo `AnimatedSprite3D`; hasta entonces no habrá sprite visible.

El billboard mantiene el sprite frente a la cámara; el cuerpo físico sigue teniendo su propia rotación. No se requiere que el sprite gire con el movimiento del enemigo.
