# Guía de defensa – Bartender VR

Cómo está armado el juego, qué script explica cada parte y qué preguntas son probables.
Repártanse los bloques: cada quien debe poder explicar el suyo **y** el resumen del juego completo. El diseño completo está en `GDD.md`.

## Resumen en 30 segundos
Simulador de bartender en VR (Meta Quest 3). También se juega en PC en modo escritorio.

Eres el bartender de un bar coreano. Tomas vasos del estante, los llenas en los dispensadores y se los entregas a los clientes, que llegan caminando con NavMesh. Tu meta es subir la **reputación del local** (0–100) antes de que acabe el turno:
- Servir bien y cumplir **encargos** la sube.
- Los errores, los clientes enojados, el vómito y las peleas la bajan.
- En 0 el bar cierra.

Los borrachos se ponen agresivos, pelean y vomitan. Se noquean con puños o bate, quedan como ragdoll y se arrastran a la puerta.

Hay 3 niveles (3, 4 y 5 min; meta de 60, 70 y 80 de reputación), dificultad adaptativa, menú, pausa y pantallas de victoria y derrota.

## Flujo del juego
`Menú (niveles · Cómo jugar · Salir) → Nivel 1 → Nivel 2 → Nivel 3 → Victoria / Derrota`

Desde la pausa o el final se puede reintentar, pasar al siguiente nivel o volver al menú.

## Bloque A – Núcleo: reglas, reputación y niveles
| Script | Qué hace |
|---|---|
| `Core/BartenderGameManager.cs` | Máquina de estados (Menu, Playing, Paused, Won, Lost), temporizador, propinas (score), combo (x1–x5), **reputación** (0–100, empieza en 50) y resistencia (0–100, se regenera). Emite eventos (`ReputationChanged`, `GameEventRaised`…) que escuchan el HUD y los encargos. Usa `Time.timeScale = 0` para congelar el juego. |
| `Core/BartenderLevelConfig.cs` | Datos de los 3 niveles: duración, meta de reputación, intervalo de clientes, paciencia, probabilidad de borrachos, máximo de clientes y probabilidad de pelea. |
| `Core/BartenderMissionBoard.cs` + `Core/BartenderMission.cs` | **Encargos**: 5 por nivel, 3 visibles a la vez. Cumplir uno da +10 de reputación y +50 de propina. El nivel 1 funciona como tutorial. |

Preguntas probables:
- **¿Cómo ganas o pierdes?**
  - Ganas si al acabar el turno la reputación es ≥ la meta.
  - Pierdes si la reputación llega a 0, si la resistencia llega a 0, o si se acaba el turno sin llegar a la meta (`Finish` en el game manager).
- **¿Qué sube y baja la reputación?**
  - Sube: servir +4 a +7, encargo +10, noquear a un borracho +5, sacarlo por la puerta +4, limpiar vómito +5.
  - Baja: error −5, cliente enojado −10, pelea −2 cada 3 s.
  - Todo pasa por `ChangeReputation`, que limita el valor con `Mathf.Clamp(…, 0, 100)`.
- **¿Cómo se calculan las propinas?**
  - 100 base × (0.6 + 0.4·bono) × combo.
  - El bono depende de qué tan exacto fue el llenado y de la paciencia que le quedaba al cliente.
- **¿Cómo funcionan los encargos?** El game manager emite `GameEventRaised(evento, detalle)` en cada caso:
  - Pedido servido, con el nombre de la bebida.
  - Vómito limpio.
  - Borracho noqueado.
  - Pelea terminada.
  - …

  Cada `BartenderMission.Apply` revisa si el evento le sirve y avanza su contador.
- **¿Cómo se pausa?** `Time.timeScale = 0`. Los menús usan tiempo sin escala.

## Bloque B – Preparar y servir bebidas
| Script | Qué hace |
|---|---|
| `Core/BartenderDispenser.cs` | Dispensador: mientras mantienes su botón con un vaso debajo, vierte el líquido de ese grifo (usa `Time.deltaTime`). |
| `BartenderDrinkGlass.cs` | Guarda cuánto líquido tiene y mezcla los colores. El líquido es una malla procedural que sigue la forma de cada vaso. Volteado se vacía. Al soltarlo cerca de un grifo se acomoda solo; cerca de un cliente, se lo entrega. |
| `BartenderOrderManager.cs` | Valida **cantidad y color**. `TryHandTo` entrega el vaso al cliente que está enfrente; `TryComplete` acepta o rechaza el pedido. |
| `Core/BartenderDrinkMenu.cs` | Recetas: Soju, Vino tinto, Refresco (N1), Vino blanco (N2), Sangría = mitad vino tinto + mitad refresco (N3). Cada una tiene color y % de llenado. |
| `Core/BartenderStationItem.cs` | Los vasos viven en el estante de atrás. Si uno se pierde o se entrega, aparece otro en su lugar. |
| `Editor/BartenderDrinkwareSetup.cs` | Construye los 8 vasos del estante, la unidad de 4 dispensadores y el **pizarrón del menú** con las recetas. |

Preguntas probables:
- **¿Cómo sabe si la bebida es correcta?** Compara el color mezclado del vaso con el color de la receta, con una tolerancia (`BartenderDrinkMenu.Matches`). También revisa que el llenado llegue al porcentaje pedido.

## Bloque C – IA y navegación
| Script | Qué hace |
|---|---|
| `Core/BartenderCustomer.cs` | Cliente con estados **Arriving → Waiting → Leaving** (normal). El borracho además pasa por **Aggressive / Brawling → Knocked → GettingUp**. Usa `NavMeshAgent`. Tiene vida, barra de vida, vomita, pelea con otros clientes, lanza vasos y se lleva el vaso en la mano al irse. |
| `Core/BartenderCustomerSpawner.cs` | Genera clientes según el nivel. **Dificultad adaptativa**: `Pressure(reputación)` va de 0.8 a 1.25 y cambia el intervalo de llegada, la paciencia y la probabilidad de borrachos. |
| `Core/BartenderRagdoll.cs` | Al noquear a alguien crea un ragdoll (12 huesos con Rigidbody y CharacterJoint). Se puede patear o arrastrar. Al levantarse se destruye y vuelve el Animator. |
| `Core/BartenderAmbientNpc.cs` | NPC de ambiente con máquina de estados: bailan, platican, caminan con NavMesh a una silla libre y se sientan, se levantan, y a veces dos se acercan cara a cara. |
| `Core/BartenderNpcHands.cs` | **IK de manos** (`OnAnimatorIK`): sentados, las manos van a las piernas; con bebida, la sostienen frente al pecho y dan sorbos. El vaso queda derecho en la palma. |

Preguntas probables:
- **¿Cuáles son las IA y en qué se diferencian?**
  - El cliente normal espera y se va (si se enoja baja la reputación).
  - El borracho se vuelve agresivo, golpea al jugador o a otros clientes, y noqueado queda como ragdoll.
  - Los NPC de ambiente tienen su propia máquina de estados.
- **¿Qué es la dificultad adaptativa?** Si vas bien, los clientes llegan más rápido y con menos paciencia. Si vas mal, te dan respiro y aparecen menos borrachos.
- **¿Por qué el NavMesh tiene radio 0.25?** Con 0.5 no cabían entre mesas y taburetes.

## Bloque D – Interfaz, menús y audio
| Script | Qué hace |
|---|---|
| `Core/BartenderUi.cs` | Fuentes (Lilita One, Ubuntu), sprites redondeados, paneles y barras compartidos. En escritorio la UI va sobre la pantalla; en VR flota frente al jugador. |
| `Core/BartenderHud.cs` | HUD: tiempo, **reputación** (barra con la marca de la meta, parpadea al bajar), propinas, resistencia, combo, **encargos**, tarjeta del pedido urgente, herramienta actual y alertas. |
| `Core/BartenderMenus.cs` | Menú principal (niveles, **Cómo jugar**, salir), pausa, victoria y derrota, con reputación, encargos y propinas. |
| `Core/BartenderMenuPointer.cs`, `BartenderPressable.cs`, `BartenderPauseInput.cs` | Apuntar y pulsar botones (rayo VR o ratón), botón 3D con resaltado, pausa con Esc, P o el botón de menú del control. |
| `Core/BartenderAudio.cs` | Efectos (servir, combo, golpes, vidrio, alerta, victoria, derrota) y música de fondo. |

## Bloque E – Jugador, combate y escena
| Pieza | Qué hace |
|---|---|
| `BartenderDesktopPlayer.cs` | Modo escritorio: CharacterController con WASD y ratón (`Time.deltaTime`). **Acciones contextuales** con E según lo que miras, con un mensaje en pantalla: tomar vaso (se desliza a la mano), servir automático (el vaso va bajo el grifo y se llena al % del pedido) o entregar al cliente (el vaso viaja a su mano). R bebe; Q lanza; F patea; clic golpea; con el trapeador, la cabeza talla el charco. |
| Beber y ebriedad (`BartenderGameManager.RegisterPlayerDrink`) | Beber devuelve resistencia y sube la ebriedad. Con ebriedad alta la cámara se mece y el servido falla un poco; en 100 te desmayas 3.5 s y baja la reputación. La ebriedad baja sola con el tiempo. |
| `Core/BartenderInventory.cs` | Puños, trapeador y bate, con manos reales (malla de Meta XR con los dedos doblados por código). |
| `Core/BartenderPunchSensor.cs` | VR: golpe si el control se mueve rápido y toca a un cliente. |
| `Core/BartenderVomit.cs` + `BartenderMop.cs` | Vómito animado: el cliente se dobla, sale un chorro de partículas y el charco crece. Baja la reputación hasta limpiarlo con el trapeador. |
| `Editor/BartenderGameSetup.cs` | Un clic (`Bartender → Configurar juego completo`): sistemas, clientes, NavMesh, estación, límites, puerta, decoración, lounge, iluminación y NPC. |
| `Editor/BartenderCasualNpcSetup.cs` | Convierte los personajes del NPC Casual Set en prefabs: materiales URP, un nivel de detalle, pelo teñido y el Animator humanoide. |
| `Editor/BartenderBuild.cs` | Genera el APK para Quest (`Builds/BartenderVR.apk`). |

## Pruebas automáticas
`Assets/Tests/PlayMode/BartenderGameplayTests.cs` tiene más de 45 pruebas:
- Menú, pausa y niveles.
- Servir, entregar el vaso al cliente y bebida equivocada.
- Reputación (sube, baja, límites y cierre del bar), encargos y dificultad adaptativa.
- Borrachos, peleas, ragdoll y vómito.
- Puerta, NPC de ambiente, y victoria o derrota.

Se ejecutan en *Window → General → Test Runner → PlayMode → Run All*.

## Mapeo contra la rúbrica
| Rubro | Dónde se cumple |
|---|---|
| Gameplay principal (objetivo, ciclo, mecánicas del GDD) | Servir → propina y reputación → encargos → meta del nivel (bloques A y B, `GDD.md`) |
| Controles y `deltaTime` | `BartenderDesktopPlayer` (CharacterController × `Time.deltaTime`), XR Interaction Toolkit en VR |
| Sistemas (valores, límites, victoria y derrota) | Reputación, resistencia, propinas y combo con `Mathf.Clamp`; `Finish(won)` |
| Niveles y progresión | 3 niveles con más clientes, borrachos y recetas nuevas, más la dificultad adaptativa |
| UI / HUD | `BartenderHud` (dinámico por eventos), `BartenderUi` (mismo estilo en todo) |
| Menús y flujo | `BartenderMenus`: principal, pausa, victoria, derrota y Cómo jugar |
| IA | `BartenderCustomer`, `BartenderAmbientNpc`, NavMesh |
| Audio y feedback | `BartenderAudio`, destello rojo al golpear, barra de reputación que parpadea, alertas |
| 3D: físicas y colliders | Rigidbody en vasos y ragdoll, CharacterController, triggers de entrega |
| 3D: cámara | Cámara XR / primera persona que no atraviesa paredes (límites invisibles) |
| 3D: modelos y animaciones | NPC Casual Set con Animator humanoide (caminar, bailar, sentarse, pelear, caer, levantarse) e IK de manos |
| 3D: materiales e iluminación | Materiales URP, luz cálida de barra, luces de fiesta, tira de luz del estante |
| 3D: escenario | Barra con paso, estante de vasos, pista de baile, mesas, lounge, puerta |
| Extra sobresaliente | Dificultad adaptativa, tutorial integrado (encargos del N1, Cómo jugar y pizarrón del menú), inventario |

## Créditos de assets
- **Sonidos:** Kenney y OpenGameArt (CC0).
- **Vasos, botellas y comida:** Kenney Food Kit (CC0).
- **Mobiliario:** Kenney Furniture Kit (CC0).
- **Bar:** paquete Korean Style Bar.
- **Clientes:** NPC Casual Set 00 (Unity Asset Store, gratuito).
- **Animaciones:** MoCapCentral (muestra).
- **Manos:** Meta XR SDK.
- **Música de fondo:** archivo aportado por el equipo.
