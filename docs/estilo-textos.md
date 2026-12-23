# Guía de estilo de los textos del juego

> Regula todo lo que lee el jugador: `Pelican4Ever/i18n/{default,es,zh-CN}.json` y su copia de respaldo [`FallbackTranslationProvider`](../Pelican4Ever.Core/Localization/FallbackTranslationProvider.cs). Las reglas comprobables las vigila [`PlayerTextStyleTests`](../Pelican4Ever.Tests/PlayerTextStyleTests.cs). No se aplica a la consola de SMAPI, la API REST ni los logs, que son para quien administra.

## 1. Tono

1. **Habla el valle, no el programa.** El texto cuenta lo que pasa en el mundo: «Ahora mismo el valle está lleno», no «Servidor completo».
2. **Frases cortas, de tú y en presente o pasado reciente:** «Has recuperado…», «¡Ya es tuya!».
3. **Un error dice qué hacer después**, sin códigos ni causas internas: «No has podido entrar. Inténtalo de nuevo.».
4. **Cada personaje conserva su voz.** Marnie es cercana, Robin práctica, los junimos hablan con misterio y Joja como un folleto comercial. Lo que dice un personaje va en primera persona.
5. **El español se escribe, no se traduce.** Se evitan los participios con género para el jugador («Te damos la bienvenida», no «Bienvenido»).
6. **Si el juego ya tiene un nombre o una frase, se usa la suya** en cada idioma («No tienes suficiente dinero.»).

## 2. Palabras que no se usan

| No | Sí |
| --- | --- |
| servidor, host, cliente, conexión | el valle; «volver a la pantalla de título» |
| anfitrión *(en festivales)* | organizador |
| mod | «Pelican 4Ever», por su nombre |
| HUD, sincronizar, checkpoint, rollover | «se ha guardado», «empieza un nuevo día» |
| offline / online | «mientras no estabas» |
| dispositivo, emparejar, código de emparejamiento | invitación, código de invitación |
| parcela, residencia, ranura | granja |
| portal, puerta de acceso | entrada |
| 12:00 *(entregas)* | mediodía |

Los comandos (`/residencias`, `/aforo`…) se citan tal cual aunque contengan una de estas palabras.

## 3. Terminología única

| Concepto | Inglés | Español | Chino |
| --- | --- | --- | --- |
| Terreno de un jugador | farm | granja | 农场 |
| Quien la fundó / quien la comparte | owner / tenant | dueño / inquilino | 主人 / 房客 |
| Granja del anfitrión | Main Farm | Granja principal | 主农场 |
| Zona de las entradas | Central Plaza | Plaza Central | 中央广场 |
| Tipos de granja | los nombres del juego: Riverland Farm, Beach Farm… | Granja fluvial, Granja en la playa… | 河边农场、海滩农场…… |
| Ampliación comprada | annex | anexo | 附属地 |
| Puesto entre jugadores | Community Market | Mercado Vecinal | 社区市场 |
| Encargo por carta | order | encargo | 订单 |
| Cajón de ventas | Shipping Bin | Cubo de entrega | 出货箱 |
| Energía / salud | Energy / Health | energía / salud | 能量 / 生命值 |
| Salas del Centro Cívico | Crafts Room, Pantry, Fish Tank, Boiler Room, Vault, Bulletin Board | Sala de manualidades, Alacena, Pecera, Sala de calderas, Caja fuerte, Tablón de anuncios | 工艺室、茶水间、鱼缸、锅炉房、金库、布告栏 |

Los puentes se citan por su nombre («Puente Oeste»), nunca por su número interno. La tabla de nombres está en [`puentes.md`](puentes.md).

## 4. Formato

- **Dinero:** cifra y `g` pegada, `{{price}}g`. Nunca «oro», «gold» ni «金币».
- **Cantidades:** `{{item}} x{{count}}`, o `(x{{stack}})` dentro de una frase.
- **Contadores:** «Libres: {{free}}» en vez de «{{free}} libres», para no fallar en singular.
- **Sin emoji, `✓` ni corchetes `「」`:** las fuentes del juego no los dibujan. Se pueden usar `•`, `—`, `…` y `×`.
- **Sin etiquetas** como `[Reloj]` o `[E / Clic]`, ni rótulos `===`.
- **Opciones de menú:** empiezan por la acción y no llevan punto final. «Marcharse» cierra un diálogo, como en el juego.
- **Cartas:** se conservan los saltos `^` y `^^` y la firma `-Marnie`.
- **Español:** comillas «», signos de apertura y mayúscula solo inicial, salvo en nombres propios.
- **Identificadores internos** como `FourCorners` o `spring13`: nunca se enseñan. El tipo de granja se muestra con `PlazaCatalogFormatter.GetFarmTypeName`.
- **Tokens:** los mismos `{{…}}` en los tres idiomas. Si un valor puede llevar artículo o género, va tras dos puntos o entre paréntesis.

## 5. Inventario

Grupo de claves (`grupo.*`), dónde lo ve el jugador y qué módulo lo muestra. Las claves dinámicas se construyen en el código con el identificador.

| Grupo | Dónde aparece | Origen |
| --- | --- | --- |
| `common`, `dialog`, `side` | Botones y palabras sueltas dentro de otros textos | Varios módulos |
| `plaza`, `badge`, `door`*, `location`, `minecart` | Bienvenida, rótulos flotantes, nombres de granjas y mapas, vagoneta | `FarmSlotModule`, `PlazaCatalogFormatter` |
| `residence` | Fundar una granja, visitas, amigos, mejoras y boda | `FarmSlotModule`, `VisitorPermissionLogic` |
| `annex`, `annex_template`*, `farm_template`* | Compra de anexos y elección del tipo de granja | `FarmSlotModule` |
| `greenhouse`, `cave` | Reparar el invernadero y elegir el uso de la cueva | `FarmSlotModule`, `PrivateFarmCaves` |
| `carpenter`, `marnie` | Diálogos de Robin y Marnie; carta y escena de adopción | `FarmSlotModule`, `ClientPetAdoptionModule` |
| `visitor`, `bombs` | Aviso rojo al tocar lo que no se puede | `VisitorGuardModule`, `BombRestrictionsModule` |
| `catalog` | Chat, respuesta a `/residencias` | `PlazaCatalogFormatter` |
| `mailbox` | Menú del buzón, encargos a tiendas y convivencia | `TownMailboxModule`, `MailOrder*` |
| `economy` | Avisos al comer, sentarse y usar el spa; icono del spa | `EconomyModule` |
| `market` | Puesto y menú del Mercado Vecinal; avisos de venta | `CommunityMarket*` |
| `junimo_echo`, `joja_contract` | Menú de los ecos y de los contratos | `JunimoEcho*`, `JojaContract*` |
| `museum` | Diálogo de Gunther y menú de la colección | `PersonalMuseumModule`, `GuntherCollectionMenu` |
| `festival` | Diálogo de Lewis, chat, avisos y carta de puntuaciones | `Festival*Module`, `FestivalScoreLogic` |
| `furnace_unlock`, `recipe_fallback` | Aviso de receta aprendida | `FurnaceUnlockModule`, `RecipeFallbackModule` |
| `chat`, `clock` | Ayuda y respuesta de `/l`, `/g` y `/time` | `ChatChannelModule`, `RealTimeClockModule` |
| `bed_logout`, `rollover`, `checkpoint`, `idle` | Avisos al dormir, guardar, cambiar de día o quedarse quieto | `BedLogoutModule`, `DailyRolloverModule`, `CheckpointModule`, `IdleKickModule` |
| `admission`, `entry`, `farmhand`, `concurrency` | Cola, motivos para no entrar, granjeros de otros y lugares llenos | `ClientSecurityModule`, `FarmSlotModule.Concurrency` |
| `restart` | Chat y aviso de una pausa del valle | `AdminApiModule` |
| `security` | Código de invitación *(hoy sin uso en el código)* | — |
| `mod_toggle` | Botón y avisos en la pantalla de título | `ModToggleModule` |

\* Claves dinámicas.

### Textos que no pasan por `i18n` a propósito

- **Consola de SMAPI, comandos `p4e_*`, skins, logs y API REST:** son para quien administra. El anuncio completo de un reinicio (`WarningAnnouncement`) también; el jugador recibe el texto breve de `restart`.
- **Motivo que escribe el administrador** en un reinicio: se muestra tal cual, entre paréntesis.

### Textos que viajan por la red

- **Motivos para no dejar entrar (`entry`):** el anfitrión manda el texto y el juego de quien entra lo reconoce y lo muestra en su idioma ([`EntryReasonText`](../Pelican4Ever.Core/Networking/EntryReasonText.cs)). Una clave nueva de este tipo se añade también a su lista `Keys`.
- **Reinicio (`restart`) y resultados de festival:** llegan en el idioma del anfitrión.

## 6. Al añadir o cambiar un texto

1. Escribe la clave en los tres JSON con los mismos tokens.
2. Si la clave existe en `FallbackTranslationProvider`, copia allí el texto de `es.json`.
3. Si creas un grupo nuevo, añádelo al inventario.
4. Ejecuta `dotnet test Pelican4Ever.Tests/Pelican4Ever.Tests.csproj -c Release`.
