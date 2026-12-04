# KeyLocker

Gestor de contraseñas local para Windows. Todo se guarda cifrado en un único archivo
SQLite dentro del perfil del usuario; nada sale del equipo.

- **.NET 10** · **WinUI 3 (Windows App SDK)** · **SQLite** · **AES-256-GCM**
- Inicio de sesión con la credencial de Windows: contraseña, Windows Hello (PIN,
  huella o rostro) o un PIN propio de KeyLocker.
- Seis códigos de recuperación de un solo uso generados al crear la bóveda.
- Importación y exportación de toda la bóveda en un archivo cifrado portable.
- Interfaz en español e inglés, tema claro/oscuro y animaciones nativas del sistema.

---

## Requisitos

| | |
|---|---|
| Sistema | Windows 10 versión 2004 (19041) o superior, x64 |
| SDK para compilar | .NET 10 SDK |
| Instalador | WiX v6 CLI (el script lo instala solo si falta) |

Para **usar** la aplicación no hace falta instalar nada más: la publicación es
*self-contained* e incluye el runtime de .NET y el Windows App SDK.

---

## Compilar y generar el instalador

Doble clic en `Compilar-KeyLocker.cmd`, en la raíz del repositorio. El progreso se ve
en la ventana y queda en `build-log.txt`. Desde PowerShell equivale a:

```powershell
pwsh ./build/build.ps1
```

El script verifica de forma estática el XAML y los recursos, comprueba los
prerrequisitos, restaura, compila, ejecuta las pruebas, publica la aplicación y
construye el MSI. Los resultados quedan en:

```
artifacts/
  publish/                      KeyLocker.exe y sus dependencias
  installer/KeyLocker-<versión>-x64.msi
```

Opciones útiles:

```powershell
Compilar-KeyLocker.cmd -SkipTests            # iteración rápida
Compilar-KeyLocker.cmd -SkipInstaller        # solo publicar
Compilar-KeyLocker.cmd -SingleFile           # además, ejecutable portable único
Compilar-KeyLocker.cmd -ReadyToRun           # compilación anticipada; pide varios GB
```

`docs/BUILD.md` cubre la verificación previa, el registro de diagnóstico y los
problemas conocidos de compilación. `docs/PENDIENTE.md` recoge lo que falta por
aplicar, empezando por compartir claves en red local.

Sobre `-SingleFile`: el Windows App SDK solo admite archivo único en aplicaciones
*unpackaged* y *self-contained*, y el ejecutable se auto-extrae en el primer
arranque. El MSI usa siempre la publicación en carpeta, que es la disposición
soportada y la que arranca más rápido.

El instalador es **por usuario** (`perUser`): no pide elevación, se instala en
`%LOCALAPPDATA%\KeyLocker\KeyLocker` y crea un acceso directo en el menú Inicio.

---

## Estructura

```
KeyLocker.sln
Directory.Build.props            versiones y propiedades comunes
build/
  build.ps1                      compilación, publicación y empaquetado
  installer/Package.wxs          definición del MSI (WiX v6)
src/
  KeyLocker.Core/                dominio: criptografía, datos, servicios
    Abstractions/                contratos
    Cryptography/                AES-GCM, PBKDF2, DPAPI, CSPRNG
    Security/                    validación de credenciales y estrategias de acceso
    Data/                        SQLite: conexión, migraciones, repositorios
    Services/                    bóveda, entradas, generador, auditoría, respaldo
    Models/ Configuration/ Exceptions/
  KeyLocker.App/                 WinUI 3
    Views/ ViewModels/ Services/ Converters/ Styles/ Strings/ Infrastructure/
tests/
  KeyLocker.Core.Tests/
docs/
  ARCHITECTURE.md  SECURITY.md
```

La capa `Core` no conoce la interfaz y no referencia WinUI; la capa `App` no
contiene lógica de cifrado ni acceso a datos.

---

## Cómo funciona el acceso

Al primer arranque KeyLocker detecta qué métodos admite el equipo y propone el
mejor disponible. Puedes elegir otro:

1. **Contraseña de Windows** — se valida con un inicio de sesión de red
   (`LogonUser`, sin crear sesión interactiva) y la contraseña alimenta la
   derivación de clave.
2. **Windows Hello** — para cuentas sin contraseña. La clave protegida por el
   hardware firma el *salt* de la bóveda; esa firma, determinista, es el material
   de clave. Requiere pasar el prompt de Hello en cada apertura.
3. **PIN de KeyLocker** — para cuentas sin credencial de Windows utilizable. Mínimo
   6 caracteres, sin repeticiones ni secuencias.

En los tres casos la clave de datos se envuelve además con DPAPI del usuario
actual, de modo que el archivo es inservible en otro perfil o en otro equipo.

**Códigos de recuperación.** Al crear la bóveda se generan seis códigos de un solo
uso. Cada uno sella su propia copia de la clave **sin DPAPI**, así que funcionan
aunque cambies la contraseña de Windows, restablezcas Hello o pierdas el perfil.
Se muestran una única vez: guárdalos fuera del equipo. Puedes emitir un juego
nuevo desde Ajustes (invalida el anterior).

---

## Importar y exportar

Ajustes → *Importar y exportar*.

La exportación produce un archivo `.klbk` con todas las entradas, cifrado con
AES-256-GCM bajo una frase de paso que eliges tú (mínimo 12 caracteres). No
depende de Windows ni de DPAPI, así que puede restaurarse en otro equipo.

La importación pide esa frase de paso y añade las entradas a la bóveda abierta.

Quien tenga el archivo y la frase de paso tiene tus contraseñas: guárdalo en
consecuencia.

---

## Dónde viven los datos

```
%LOCALAPPDATA%\KeyLocker\keylocker.db        bóveda cifrada
%LOCALAPPDATA%\KeyLocker\Backups\            carpeta sugerida para archivos .klbk
```

Borrar `keylocker.db` elimina la bóveda de forma irreversible.

---

## Pruebas

```powershell
dotnet test tests/KeyLocker.Core.Tests/KeyLocker.Core.Tests.csproj
```

Cubren el sellado AES-GCM (incluida la detección de manipulación), el generador,
el evaluador de fortaleza, la política de PIN, los códigos de recuperación y el
ciclo completo de persistencia en SQLite.

---

Detalles de diseño en [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) y el modelo de
amenazas en [`docs/SECURITY.md`](docs/SECURITY.md).

---

## Licencia

Keyward se distribuye bajo la [PolyForm Noncommercial License 1.0.0](LICENSE.md).
Puedes usarlo, estudiarlo y modificarlo con fines no comerciales. Todo uso comercial
queda reservado al autor, Darren Arauz.
