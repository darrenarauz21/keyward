# Arquitectura

## Capas

```
Keyward.App  (WinUI 3)        Views · ViewModels · Servicios de UI
       │  depende de
       ▼
Keyward.Core (biblioteca)     Servicios de dominio
                                Criptografía · Datos · Seguridad
       │
       ▼
SQLite (archivo local)          Metadatos en claro · payloads cifrados
```

`Core` no referencia WinUI y no sabe que existe una interfaz gráfica. `App` no
contiene lógica de cifrado ni SQL. La comunicación entre ambas ocurre solo a
través de las interfaces de `Core/Abstractions`.

## Composición de dependencias

Un único punto de registro por capa:

- `CoreServiceCollectionExtensions.AddKeywardCore` — repositorios, criptografía,
  estrategias de autenticación y servicios de dominio.
- `AppHost.Initialize` — servicios de UI y view models, sobre el registro anterior.

El contenedor se construye con `ValidateOnBuild` para que un registro incompleto
falle al arrancar y no en mitad de una pantalla.

## Modelo de datos

| Tabla | Contenido en claro | Contenido cifrado |
|---|---|---|
| `vault_metadata` | salt, iteraciones, SID del propietario, método de acceso, fechas | clave de datos envuelta, comprobación de clave |
| `recovery_codes` | salt, fecha de emisión y de uso | copia sellada de la clave de datos |
| `credentials` | id, carpeta, favorito, fechas | nombre, usuario, contraseña, URL, notas, campos propios |
| `folders` | id, orden, fechas | nombre e icono |
| `settings` | preferencias no sensibles | — |

Solo se dejan en claro los campos que la aplicación necesita para ordenar, filtrar
e indexar sin abrir la bóveda. Todo lo identificable viaja dentro de un único
*payload* JSON sellado por registro.

Formato de un payload:

```
[versión:1][nonce:12][ciphertext:n][tag:16]
```

El *associated data* de cada payload es `keyward.<ámbito>.<id del registro>`, así
que un blob no puede moverse de una fila a otra sin que la verificación falle.

## Migraciones

`MigrationCatalog` es una lista ordenada e inmutable de scripts. `DatabaseInitializer`
lee `PRAGMA user_version`, aplica solo lo pendiente dentro de una transacción y
actualiza la versión. Un esquema más nuevo que el binario provoca
`VaultSchemaException` en lugar de un fallo silencioso.

Regla: nunca se edita una migración publicada; se añade la siguiente.

## Autenticación

`IAuthenticationStrategy` tiene una implementación por método. Cada una solo
verifica al usuario y devuelve una *key phrase*; envolver y abrir la clave es
responsabilidad exclusiva de `VaultService`. Añadir un método nuevo (una llave
FIDO2, por ejemplo) significa añadir una implementación y registrarla, sin tocar
el servicio de bóveda.

`AuthMethodProbe` consulta a todas las estrategias qué está disponible en el equipo
y propone la mejor para el primer arranque.

## Ciclo de vida de la bóveda

```
InitializeAsync   crea el esquema, genera la clave, la sella y emite 6 códigos
UnlockAsync       verifica la credencial, abre la clave, comprueba integridad
RotateProtection  vuelve a sellar tras un cambio de contraseña o PIN
RecoverAsync      abre con un código de un solo uso y vuelve a sellar
Lock              borra la clave de memoria
```

`VaultSession` es el único objeto que retiene la clave de datos. La entrega
prestada dentro de `UseKey` y la pone a cero al bloquear. Nada más en la
aplicación guarda una referencia a la clave.

## MVVM

- Los view models heredan de `ObservableViewModel` y usan los generadores de
  CommunityToolkit.Mvvm; no conocen controles.
- Las vistas se limitan a enlazar y a traducir eventos de controles que no admiten
  binding de secretos (`PasswordBox.Password` nunca se enlaza: se copia en el
  handler y se limpia al cerrar).
- La navegación pasa por `INavigationService`; los diálogos por `IDialogService`.

## Internacionalización

Todo el texto visible se resuelve con `ILocalizationService`. En XAML se usa la
extensión de marcado `{infra:Localize Key=...}`; en código, `GetString`. Los
recursos viven en `Strings/{idioma}/Resources.resw` y se compilan en `resources.pri`.

Añadir un idioma: crear la carpeta con su `Resources.resw`, registrarla en el
`.csproj` y añadir su etiqueta BCP-47 a `AvailableLanguages` y a las opciones de
Ajustes. No hace falta tocar ninguna vista.

## Animaciones

Se usan exclusivamente transiciones del sistema (`EntranceThemeTransition`,
`AddDeleteThemeTransition`, `RepositionThemeTransition`, `DrillInNavigationTransitionInfo`)
y el fondo Mica. Así la aplicación respeta automáticamente la preferencia de
"efectos de animación" de Windows y no hay temporizadores propios que mantener.
