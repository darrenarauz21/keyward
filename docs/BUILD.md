# Compilación

## Ejecutar

Doble clic en `Compilar-Keyward.cmd`, en la raíz del repositorio. El progreso se ve
en la ventana y queda además en `build-log.txt`.

Acepta los argumentos de `build/build.ps1`:

| Argumento | Efecto |
|---|---|
| `-SkipTests` | Omite las pruebas. Solo para iteración local |
| `-SkipInstaller` | Se detiene después del publish, sin generar el MSI |
| `-SingleFile` | Añade un ejecutable portable junto al publish por carpeta |
| `-ReadyToRun` | Compila por adelantado. Ver más abajo |

## Requisitos

- SDK de .NET 10.
- WiX v6 como herramienta global. El script lo instala si falta.

## Verificación previa

`build/preflight.ps1` corre antes de restaurar y tarda un par de segundos. Cubre lo
que el compilador no ve y que solo aparecería en ejecución:

| Comprobación | Qué evita |
|---|---|
| Cada XAML es XML válido | Una etiqueta sin cerrar tras un minuto de compilación |
| Cada manejador nombrado en XAML existe en su code-behind | `Click="OnGuardar"` sin método |
| Cada `.resw` parsea y no tiene claves duplicadas | La última definición gana en silencio |
| Todas las culturas tienen el mismo conjunto de claves | Texto que aparece en inglés y falta en español |
| Cada clave literal usada existe en la cultura neutra | Una etiqueta vacía en la interfaz |

Las claves compuestas en ejecución (`GetString($"Health_Issue_{kind}")`) no se pueden
resolver de forma estática: el script las lista para revisarlas a mano.

No sustituye a las pruebas unitarias ni a la compilación; ataca la clase de error que
ninguna de las dos detecta a tiempo.

## ReadyToRun

Está **desactivado** por defecto.

Con `PublishReadyToRun` activo, crossgen2 tiene que recorrer el grafo completo del
Windows App SDK autocontenido y necesita varios GB de memoria. En un equipo ajustado
falla así, ya con la compilación y las pruebas en verde:

```
Microsoft.NET.CrossGen.targets(467,5): error :
System.OutOfMemoryException: Insufficient memory to continue the execution of the program.
   at ILCompiler.DependencyAnalysis.ReadyToRun.ImportSectionNode.AddImport(...)
```

Solo afecta al arranque en frío, nunca al comportamiento ni a la seguridad, así que
no compensa perder la compilación por ello. Para activarlo:

```
Compilar-Keyward.cmd -ReadyToRun
```

En ese modo el proyecto pasa `--parallelism:1` a crossgen2: compila un ensamblado a
la vez, lo que baja el pico de memoria a costa de tardar más.

## Registro

`build/run-build.ps1` refleja cada línea en la consola y en el registro a la vez, en
lugar de guardar el resultado para el final. Si `build-log.txt` está abierto en otra
aplicación y no se puede escribir, usa un archivo con marca de tiempo al lado y
continúa: perder el registro no debe costar la compilación.

## Salidas

Todo cuelga de `artifacts/`, que el script borra al empezar:

| Ruta | Contenido |
|---|---|
| `artifacts/publish/` | Aplicación autocontenida, `Keyward.exe` incluido |
| `artifacts/portable/` | Ejecutable único, solo con `-SingleFile` |
| `artifacts/installer/` | `Keyward-<versión>-x64.msi` |

## Versión

Un único `VersionPrefix` en `Directory.Build.props`. `AssemblyVersion`, `FileVersion`
y la versión del MSI derivan de él. Con el `UpgradeCode` fijo y `MajorUpgrade`, una
versión nueva reemplaza la instalación anterior en lugar de convivir con ella.

## Problemas conocidos

### CS2012: no se puede abrir el `.pdb` para escribir

> La operación solicitada no se puede realizar en un archivo con una sección
> asignada a usuario abierta.

Los nodos de MSBuild y el servidor de compilación de Roslyn siguen vivos después del
comando que los lanzó y mantienen mapeados en memoria los PDB de la compilación
anterior. Tras una compilación que murió a medias, la siguiente falla sobre un
archivo que aparentemente nadie usa. Borrar `obj` no sirve: el bloqueo lo tiene un
proceso, no el disco.

Se ataca en tres frentes:

1. `dotnet build-server shutdown` y `MSBUILDDISABLENODEREUSE=1` antes de restaurar,
   para no dejar la misma trampa al terminar.
2. Se detienen `crossgen2`, `testhost` y `VBCSCompiler`, que el paso anterior no
   alcanza y que mantienen sus entradas mapeadas en memoria.
3. `DebugType=embedded` para toda la solución: los símbolos van dentro del ensamblado
   y no se genera ningún `.pdb` suelto, así que no hay archivo que bloquear. El
   script borra los que hayan quedado de compilaciones anteriores.

Si aun así reaparece, hay un Visual Studio o un `dotnet watch` abierto sobre la misma
solución; ciérralo.

### La app en ejecución bloquea sus propios binarios

El script se detiene si encuentra el proceso `Keyward`. Ciérralo, incluido el icono
de la bandeja del sistema, y vuelve a ejecutar.

### `build-log.txt` abierto en otra aplicación

No detiene nada: el registro pasa a un archivo con marca de tiempo al lado.

## Diagnóstico en ejecución

Un fallo no controlado bloquea la bóveda y termina el proceso: para el usuario la
ventana desaparece y la sesión se cierra, sin dejar rastro de por qué. Ahora queda
registrado en:

```
%LOCALAPPDATA%\Keyward\logs\keyward.log
```

Solo se escriben fallos —tipo de excepción, mensaje y pila—, nunca contenido de la
bóveda. El archivo se recicla al superar 512 KB.

Se cubren las tres vías por las que un proceso .NET puede morir en silencio: la
excepción no controlada de la interfaz, la del dominio de aplicación y la tarea cuya
excepción nadie observó.

Además, los manejadores `async void` que WinUI exige para los eventos pasan por
`UiFailureBoundary`. Una excepción que escapa de uno de ellos no tiene quien la
capture y llega al último recurso, que mata el proceso; ahora se registra y se
informa al usuario sin costarle la sesión.
