# GDD – Bartender VR

Documento de diseño del juego tal como está implementado. Cada mecánica indica el script que la implementa.

## 1. Concepto
| | |
|---|---|
| Género | Simulador de gestión / acción en primera persona |
| Plataforma | Meta Quest 3 (VR, APK Android); también se juega en PC en modo escritorio |
| Motor | Unity 6000.6 (URP), XR Interaction Toolkit, NavMesh |
| Jugadores | 1 |
| Ambiente | Bar coreano de noche: música de fondo, luces de fiesta, gente bailando y platicando |

**Premisa:** eres el bartender de un bar con mala fama. Durante tu turno tienes que atender a los clientes, mantener el orden y subir la **reputación del local**. Si la reputación cae a 0, el bar cierra.

## 2. Objetivo y condiciones
- **Objetivo del nivel:** terminar el turno (3, 4 o 5 minutos) con la reputación igual o mayor a la meta del nivel (60, 70 u 80 sobre 100).
- **Victoria:** se acaba el tiempo y la reputación ≥ meta. Lleva a la pantalla de victoria y al siguiente nivel.
- **Derrota:** cualquiera de estas condiciones:
  - La reputación llega a 0 (el bar cerró).
  - La resistencia del bartender llega a 0, por golpes de los borrachos.
  - Se acaba el turno sin alcanzar la meta.
- La partida inicia con reputación 50 y resistencia 100.

## 3. Ciclo de juego (acción → consecuencia → recompensa)
1. Llega un cliente por la puerta y camina a la barra con NavMesh. Pide una bebida y su paciencia empieza a bajar.
2. El bartender toma un vaso del estante de atrás, lo pone bajo el dispensador correcto y mantiene el botón hasta el porcentaje pedido.
3. Entrega el vaso en la barra frente al cliente. El cliente lo toma y se va con él en la mano.
4. Consecuencias:
   - **Bien servido:** propina (puntos × combo) y la reputación sube.
   - **Bebida equivocada:** el cliente la rechaza, se vacía el vaso, se pierde el combo y la reputación baja.
   - **Se acaba la paciencia:** el cliente normal se va enojado (−10 de reputación) y el borracho se vuelve agresivo.
5. Los **encargos** cumplidos dan +10 de reputación y +50 de propina.

## 4. Mecánicas obligatorias
| Mecánica | Descripción | Script |
|---|---|---|
| Servir bebidas | Vaso + dispensador (mantener botón), color y cantidad validados | `BartenderDispenser`, `BartenderDrinkGlass`, `BartenderOrderManager` |
| Recetas | Soju, Vino tinto, Refresco (N1), Vino blanco (N2), Sangría = mezcla (N3) | `BartenderDrinkMenu` |
| Reputación del local | 0–100, sube y baja con las acciones; 0 = derrota; meta para ganar | `BartenderGameManager` |
| Encargos | 3 activos a la vez, 5 por nivel; el N1 funciona como tutorial | `BartenderMissionBoard`, `BartenderMission` |
| Clientes con IA | Llegar → esperar → irse (normal) / agresivo → pelear → noqueado (borracho) | `BartenderCustomer`, `BartenderCustomerSpawner` |
| Combate | Puños, bate y trapeador; los noqueados quedan como ragdoll que se puede patear o arrastrar | `BartenderInventory`, `BartenderRagdoll`, `BartenderPunchSensor` |
| Peleas entre clientes | Los borrachos se golpean y se lanzan vasos; la pelea resta reputación mientras dure | `BartenderCustomer`, `BartenderThrownGlass` |
| Limpieza | El vómito resta reputación hasta limpiarlo con el trapeador | `BartenderVomit`, `BartenderMop` |
| Resistencia | Baja con golpes, se regenera y se recupera más rápido sentado | `BartenderGameManager`, `BartenderDesktopPlayer` |
| Beber / ebriedad | El bartender puede beber (R o llevarse el vaso a la boca en VR): recupera resistencia pero sube la ebriedad (vista y pasos mareados, servido impreciso). Al llegar a 100 se desmaya (−12 reputación) | `BartenderGameManager.RegisterPlayerDrink`, `BartenderDrinkGlass.Sip` |
| Acciones contextuales | En escritorio, E hace lo que corresponde a lo que miras: tomar vaso, servir automático en el dispensador (llena al % del pedido) o entregar al cliente; un mensaje lo indica | `BartenderDesktopPlayer` |
| Combo | x1 a x5 por pedidos seguidos sin error | `BartenderGameManager` |
| Dificultad adaptativa | Según la reputación, los clientes llegan más o menos seguido, con más o menos paciencia y más o menos borrachos | `BartenderCustomerSpawner.Pressure` |

## 5. Reputación (valores)
| Acción | Reputación |
|---|---|
| Pedido bien servido | +4 a +7 (más si fue rápido) |
| Encargo cumplido | +10 |
| Sacar a un borracho (noquearlo) | +5 |
| Arrastrar a un noqueado a la puerta | +4 |
| Limpiar un vómito | +5 |
| Bebida equivocada / error | −5 |
| Vómito sin limpiar | −5 cada 25 s |
| Cliente se va enojado o lo golpeas | −10 |
| Pelea en curso | −2 cada 3 s |
| Desmayarse de borracho | −12 |

Los valores se limitan a 0–100 con `Mathf.Clamp`.

## 6. Niveles y progresión
| Nivel | Turno | Meta | Clientes | Novedad |
|---|---|---|---|---|
| 1 – Tarde tranquila | 3 min | 60 | cada ~14 s, máx. 3, 10 % borrachos | Tutorial con encargos guiados, 3 bebidas |
| 2 – Hora pico | 4 min | 70 | cada ~10 s, máx. 4, 25 % borrachos | Vino blanco, vómito, borrachos agresivos |
| 3 – Noche loca | 5 min | 80 | cada ~7 s, máx. 5, 40 % borrachos | Sangría (mezcla), peleas frecuentes, arrastrar noqueados |

La dificultad sube por nivel (más clientes, menos paciencia, más borrachos y peleas) y se ajusta durante la partida con la dificultad adaptativa.

## 7. Encargos por nivel
- **N1:**
  1. Entrega tu primer pedido.
  2. Sirve 2 Soju.
  3. Sirve 3 pedidos seguidos sin fallar.
  4. Sirve 2 Refrescos.
  5. Atiende a 8 clientes.
- **N2:**
  1. Sirve 2 Vino blanco.
  2. Limpia un vómito.
  3. Noquea a un borracho.
  4. Sirve 4 pedidos seguidos.
  5. Atiende a 10 clientes.
- **N3:**
  1. Sirve 2 Sangrías.
  2. Termina una pelea.
  3. Arrastra a un noqueado a la puerta.
  4. Limpia 2 vómitos.
  5. Sirve 5 pedidos seguidos.

## 8. Personajes e IA
- **Cliente normal:**
  - Pide una bebida y espera con paciencia limitada.
  - Si lo sirves, toma el vaso y se va.
  - Si lo golpeas, se va enojado.
- **Borracho:**
  - Tiene más vida (3) y puede vomitar.
  - Al acabarse la paciencia ataca al bartender o empieza una pelea con otro cliente.
  - Noqueado, queda como ragdoll y se levanta después de 7 s.
- **NPC de ambiente:**
  - Bailan en la pista, platican, se sientan y tienen bebidas en la mano.
  - Cambian de actividad solos y caminan con NavMesh. A veces una pareja se acerca.

## 9. Controles
| Acción | Escritorio | VR (Quest) |
|---|---|---|
| Moverse / mirar | WASD + ratón (Shift correr, Espacio saltar) | Stick izquierdo / cabeza |
| Tomar vaso / servir / entregar / sentarse | E (según lo que mires) | Grip (soltar junto al grifo o al cliente) |
| Beber | R con un vaso lleno | Llevar el vaso a la boca |
| Golpear / usar herramienta | Clic izquierdo | Movimiento del control |
| Lanzar / patear | Q o clic derecho / F | Soltar con fuerza / — |
| Cambiar herramienta | 1, 2, 3 o rueda | Botón B |
| Pausa / ayuda | Esc o P / H | Botón menú |

## 10. Interfaz
- **HUD:**
  - Tiempo.
  - Reputación con barra y marca de la meta (parpadea al bajar).
  - Propinas.
  - Resistencia y combo.
  - Encargos activos.
  - Tarjeta del pedido urgente: bebida, receta, color, % y paciencia.
  - Herramienta actual y alertas breves.
- **Menús:** principal (niveles, Cómo jugar, salir), pausa (reanudar, reiniciar, menú), victoria (siguiente nivel, repetir, menú) y derrota (reintentar, menú).

## 11. Arte y audio
- **Modelos y arte:**
  - Bar: paquete Korean Style Bar.
  - Muebles y comida: Kenney Furniture/Food Kit (CC0).
  - Clientes: NPC Casual Set 00.
  - Animaciones: MoCapCentral.
  - Manos: Meta XR SDK.
- **Iluminación cálida de bar:**
  - Luces de fiesta que cambian de color.
  - Bola de espejos.
  - Tira de luz en el estante.
- **Audio:**
  - Música de fondo del equipo.
  - Efectos de servir, combo, golpes, vidrio, alerta, victoria y derrota (Kenney / OpenGameArt, CC0).

## 12. Alcance técnico
- Pruebas automáticas en modo PlayMode: `Assets/Tests/PlayMode/BartenderGameplayTests.cs`.
- La escena se construye con `Bartender → Configurar juego completo` (`Editor/BartenderGameSetup.cs`).
- Build: `BartenderBuild.BuildAndroidBatch` genera `Builds/BartenderVR.apk`.
