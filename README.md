# RA Room

Aplicación de realidad mixta para **Meta Quest 3** (asignatura SGI). El usuario ve su habitación real a través del visor y la decora con muebles y objetos virtuales usando **solo las manos**: un sofá, una silla o una cama en el suelo, una lámpara sobre la mesa, un cuadro, una balda, una canasta o una diana en la pared que elija, una planta encima de la balda, una pelota para encestar y dardos para lanzar a la diana.

Continúa nuestro configurador de interiores en realidad virtual (VR Room). Ahora la colocación, las colisiones y la apariencia de los objetos dependen de la habitación real.

## Qué hace

| Parte | Cómo se ha hecho |
|---|---|
| **Passthrough** | Building Block *Passthrough*: la habitación real se ve durante toda la experiencia. |
| **Oclusión** | Con la malla 3D escaneada: se dibuja invisible (solo profundidad) antes que los muebles, de modo que una mesa o una pared real tapa la parte del mueble virtual que queda detrás. Se puede activar y desactivar desde el menú para comparar. Probamos también la Depth API de Meta (profundidad en tiempo real), pero por Link desplazaba la habitación y bajaba mucho los FPS. |
| **Reconocimiento de la habitación** | MR Utility Kit carga la habitación escaneada por el Quest: planos (suelo, mesas, paredes) y la **malla 3D** (`GLOBAL_MESH`, Building Block *Effect Mesh*), que se dibuja con una rejilla y sirve como geometría de colisión. |
| **Reglas de colocación** | Con los planos: el sofá, la silla y la cama van al suelo; la lámpara y la planta, sobre una mesa (o lo que haya debajo); el cuadro, la balda, la canasta y la diana se pegan a la pared más cercana con su orientación. La pelota y los dardos no tienen regla: se lanzan con la mano. Cada pared es distinta: al llevar la balda a otra pared, se gira para quedar plana contra la nueva. La balda sirve de apoyo para otros objetos. |
| **Colisión con la malla** | Mientras se arrastra un objeto, su caja se lanza contra la malla escaneada y se para en el contorno del objeto real. Al soltarlo se comprueba que el sitio no se mete dentro de algo real; si se mete, vuelve a donde estaba. Una silueta verde o roja indica si el sitio es válido. |
| **Manos** | Sin mandos. Palma izquierda hacia arriba: menú. Botones *poke* (se pulsan con el índice). Coger con la mano para mover; girar la muñeca para rotar; con las dos manos, cambiar el tamaño (del 50 % al 200 %). |
| **Menú y control** | Catálogo (sofá, lámpara, cuadro, balda, planta, silla, cama, canasta, pelota, diana, dardo) y edición del objeto seleccionado: color, acabado (mate, brillante, metálico), duplicar, borrar, reiniciar la decoración y activar/desactivar la oclusión. |

## Cómo se usa

1. Al empezar aparece un texto con las instrucciones y, en uno o dos segundos, la malla de la habitación.
2. **Gira la palma izquierda hacia arriba**: encima de la mano aparece el menú.
3. Pulsa un botón del **Catálogo** con el **índice derecho**: el objeto aparece delante de ti. El cuadro y la balda aparecen directamente en la pared que tienes delante.
4. **Coge** el objeto con la mano para moverlo. Gira la muñeca para girarlo. Cógelo con **las dos manos** y sepáralas o júntalas para cambiar su tamaño.
5. El último objeto que coges queda **seleccionado** (un rombo azul encima). En la columna **Objeto** del menú puedes cambiarle el color y el acabado, duplicarlo o borrarlo.
6. **Canasta**: pon la canasta en una pared, coge la pelota y lánzala. Si entra por el aro, suena un aviso y aparece «¡Canasta!» con el número de canastas.
7. **Diana**: pon la diana en una pared y pulsa *Dardo* (aparece flotando delante de ti). Cógelo y lánzalo: si da en la diana con fuerza se queda clavado y salen los puntos (sector, doble, triple, 25 o diana de 50) y el total.
8. **Oclusión: Sí/No** activa o desactiva la oclusión para ver la diferencia.

## Requisitos

- Unity **6000.5.0f1**, plataforma **Meta Quest**.
- Meta XR SDK **209** (Core, Interaction SDK, MR Utility Kit), instalado desde el Asset Store / Package Manager.
- Meta Quest 3 con la habitación escaneada (**Configuración del espacio / Space Setup**), mejor sin personas en la sala para que la malla salga limpia.
- App **Meta Quest Link** en el PC, con **Passthrough over Meta Quest Link** y **Spatial data over Meta Quest Link** activados (Settings > Beta/Developer).

## Cómo probarlo (Link + Play)

1. Conecta las gafas al PC con Meta Quest Link (cable o Air Link).
2. Abre el proyecto en Unity y la escena `Assets/Scenes/SampleScene.unity`.
3. Dale a **Play**. La app se ve en las gafas con el passthrough y la habitación escaneada.

En la consola de Unity, los mensajes `[RA Room]` dicen qué está pasando (habitación cargada, objetos creados y colocados, estado de la oclusión).

En **Project Settings > XR Plug-in Management > OpenXR**, las características **Meta Quest: Session** y **Meta Quest: Occlusion** tienen que estar **desactivadas**: con ellas, MR Utility Kit y la sesión de Unity se pelean por la posición del mundo.

### Problemas conocidos

- **Pantalla negra por Link**: en los presets de URP (`Assets/Settings/Project Configuration`, *Android Preset* y *Standalone Preset*) tiene que estar desactivado **Tile-Only Mode**. Hay que cambiarlo desde el Inspector. El *Project Setup Tool* de Meta lo vuelve a activar con la tarea recomendada *On-tile post-processing*: hay que marcarla como **Ignore**.
- **Gafas gestionadas de la FIB**: en una build instalada (Build And Run) el sistema bloquea el acceso a los datos de la habitación (`ERROR_PACKAGE_UNTRUSTED`, -10035). Por eso la app se prueba por Link + Play, como en la guía de la asignatura.
- **Malla con agujeros**: el escaneo puede dejar huecos en el suelo (por ejemplo, donde estaba el usuario). Hay un suelo invisible a la altura del suelo real para que nada caiga por ellos.

## Estructura

Todo el código propio está en `Assets/_Project/Scripts`. Cada componente se crea solo al cargar la escena; la escena solo lleva los Building Blocks de Meta (Camera Rig, Passthrough, Interactions Rig, Effect Mesh, MR Utility Kit y Grab Interaction, que se usa como plantilla de los objetos).

| Archivo | Qué hace |
|---|---|
| `HandMenu.cs` | Menú de la palma (botones *poke*), instrucciones al empezar. |
| `RoomFurniture.cs` | Catálogo, creación de objetos con física, selección, color/acabado, duplicar, borrar, reiniciar. |
| `FurnitureModels.cs` | Forma de cada objeto con piezas simples y su material. |
| `FurniturePlacement.cs` | Reglas de colocación con los planos, colisión con la malla al arrastrar, validación, silueta, escala. |
| `HoopScore.cs` | Detecta cuándo la pelota entra por el aro y lo celebra. |
| `DartBoard.cs` / `DartStick.cs` | Puntos de la diana; vuelo del dardo, clavarse y despegarse al cogerlo. |
| `OcclusionController.cs` | Oclusión con la malla de la habitación y su activación desde el menú. |
| `OVRLogFilter.cs` | Solo en el Editor: evita que los mensajes repetidos del plugin de Meta llenen la consola y bajen los FPS. |
| `Assets/_Project/Shaders/RoomMeshGrid.shader` | Rejilla con la que se dibuja la malla de la habitación. |
| `Assets/_Project/Shaders/RoomMeshOccluder.shader` | Malla invisible que tapa los muebles que quedan detrás de objetos reales. |

## Uso de IA

Este proyecto se ha desarrollado con la ayuda de un asistente de IA (Claude, de Anthropic, mediante Claude Code). El asistente propuso y escribió buena parte del código y de la configuración, siguiendo las decisiones de diseño y las pruebas que hicimos en las gafas en cada paso. Todo se ha probado en un Meta Quest 3 real.
