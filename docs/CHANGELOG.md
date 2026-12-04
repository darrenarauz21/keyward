# Historial de versiones

El MSI reemplaza la instalación anterior: instalar una versión nueva no deja una
segunda aplicación. La bóveda y los ajustes se conservan.

## 1.6.0

### Compartir por red local

Una pestaña nueva, **Red local**. Al abrirla aparecen los equipos de la red que también
tienen Keyward abierto en esa pantalla. Cada uno se muestra con el nombre que tú le
pongas y, debajo, el nombre real de la máquina.

Eliges uno, pulsas **Vincular**, y los dos equipos muestran ocho dígitos. Miras la otra
pantalla, compruebas que son idénticos, y los dos confirmáis. A partir de ahí podéis
pasaros entradas directamente, cifradas de extremo a extremo, sin archivos y sin frases
de paso.

### Por qué los dos lados confirman

Podría parecer más cómodo que uno muestre el código y el otro lo teclee. No lo es:
si alguien se interpone entre los dos equipos, cada lado ve un código **distinto**.
Quien teclea lo detecta al no coincidir, pero quien solo pulsó «Aceptar» ya se vinculó
con el atacante sin enterarse. Y teclear un código que tu propia pantalla ya muestra no
comprueba nada.

Por eso los dos equipos muestran los dígitos y los dos tienen que decir que coinciden.

### Solo lo que tú elijas

Enviar nunca manda la bóveda entera. El diálogo abre con **nada seleccionado** y va
exactamente lo que marques, entrada por entrada, para ese equipo.

Un equipo no vinculado no puede meterte nada: a diferencia de un archivo, que tú eliges
abrir e inspeccionar, una transferencia de red llega sin pedirla, así que solo se acepta
de un equipo con el que realmente vinculaste.

### Anular la vinculación

Cualquiera de los dos lados puede cortarla, y se corta en los dos. Después hay que
volver a vincular y a comparar los dígitos. Lo que ya se envió se queda donde fue: eso
no se puede deshacer, y el historial sigue diciendo qué tiene cada quien.

### Solo mientras miras

El anuncio en la red corre únicamente mientras la pantalla de Red local está abierta.
Decir «esta máquina tiene una bóveda de contraseñas» es una revelación pequeña pero
real, y no hay razón para hacerla mientras estás en otra parte de la aplicación.

## 1.5.0

### Compartir claves con compañeros, sin frase de paso

Hasta ahora, pasarle una clave a alguien significaba exportar un `.klbk` y mandarle la
frase de paso por otro canal. Esa frase era el eslabón débil: quien la interceptara
abría el archivo entero.

Ahora cada bóveda tiene una **identidad**. Intercambias tarjetas con tus compañeros una
vez, y a partir de ahí el archivo que les mandas va cifrado a su clave pública y firmado
con la tuya. Solo esa persona puede abrirlo. No hay nada que compartir por otro canal.

La identidad es una semilla de 32 bytes guardada bajo la misma clave que tus contraseñas:
está tan protegida como ellas. De ella salen las dos claves P-256, una para firmar y otra
para el acuerdo de claves.

### Los dígitos de verificación

Cifrar no basta. Si alguien sustituye la tarjeta de tu compañero por la suya en el
camino, tu archivo va cifrado —perfectamente— a ese alguien.

Por eso cada par de personas comparte **diez grupos de cinco dígitos**. Los dos ven
exactamente los mismos. Se leen por teléfono o en persona, nunca por el canal que
usasteis para intercambiar las tarjetas: quien haya sustituido las tarjetas también
controla ese canal.

Un contacto nace **sin verificar** y la aplicación lo dice en la lista, al enviarle algo
y al recibir de él. Verificar exige marcar explícitamente que comparaste los dígitos
fuera de la aplicación.

### Qué tiene cada quien

Cada entrada que sale queda registrada con quién la recibió y cuándo. Cuando alguien deja
el equipo, el botón «Qué tiene» lista exactamente lo que hay que rotar.

Ese registro **sobrevive a borrar el contacto**, a propósito: perder el nombre no puede
hacerte perder la lista de lo que se llevó.

### Empezar una identidad nueva

Se puede, y es ruidoso a propósito: todos tus contactos vuelven a aparecer sin verificar
y tienen que comparar dígitos contigo otra vez. Si fuera silencioso, sería
indistinguible de un atacante sustituyendo tus claves.

## 1.4.0

### Papelera con 30 días de retención

Eliminar una entrada ya no es irreversible. La entrada pasa a la papelera, donde
sigue recuperable durante 30 días, y solo después se borra de verdad. La purga corre
al desbloquear la bóveda, no solo al abrir la pantalla: una promesa que únicamente se
cumple si miras no es una promesa.

La entrada en la papelera conserva su carga cifrada intacta; lo único que cambia es
una marca de tiempo. Un guardado normal no puede resucitarla, y borrarla dos veces no
alarga su plazo.

Borrar a mano desde la papelera, o vaciarla entera, sí pide confirmación: ahí es donde
la carga cifrada desaparece de verdad.

### Carpetas, por fin con interfaz

Las carpetas existían en el motor desde la primera versión y no había forma de usarlas.
Ahora se crean, renombran y eliminan desde la bóveda, se asignan al editar una entrada
y filtran la lista. Eliminar una carpeta **no** borra sus entradas: simplemente vuelven
a quedarse sin carpeta.

### Campos personalizados editables

Igual que las carpetas: se guardaban y se leían, pero no se podían editar. El editor
permite añadirlos, nombrarlos, marcarlos como secretos y quitarlos. En la bóveda se ven
junto al resto de los datos, y los marcados como secretos se ocultan con el mismo botón
de revelar que la contraseña.

### Minimizar ya no cierra la sesión

Minimizar minimiza, y nada más: la bóveda sigue abierta. Cerrar con la equis es lo que
termina la sesión, y deja la aplicación en el área de iconos ocultos para volver a
entrar sin relanzarla. Desaparece el ajuste «bloquear al minimizar», que ya no podía
significar nada.

### La aplicación pasa a llamarse Keyward

El nombre anterior, KeyLocker, chocaba con productos ya existentes en el mismo
terreno: DigiCert KeyLocker (custodia de claves para firma de código), un gestor de
contraseñas homónimo en la Microsoft Store y KeyLockr en la App Store. *Ward* es la
pieza de la cerradura que solo deja pasar a la llave correcta, y a la vez el verbo
inglés de proteger.

**Tu bóveda no se toca.** La actualización conserva las contraseñas, los códigos de
recuperación, el registro de Windows Hello y los archivos exportados. Las cadenas
internas que el cifrado usa para sellar los datos mantienen el nombre antiguo a
propósito: cambiarlas dejaría las bóvedas existentes imposibles de abrir.

Una instalación previa se actualiza encima, sin quedar duplicada. La bóveda sigue
abriéndose donde ya está, en `%LOCALAPPDATA%\KeyLocker`; las instalaciones nuevas
usan `%LOCALAPPDATA%\Keyward`. No se mueve ni se copia nada.

### El nombre del desarrollador y la versión en Ajustes

La sección «Acerca de» muestra ahora la versión instalada y el desarrollador,
Darren Arauz, junto a las rutas de la base de datos y de las copias.

## 1.3.0

### Segundo factor (TOTP)

Opcional por entrada, nunca obligatorio: una entrada sin semilla no muestra nada y
no cambia en nada. El campo acepta lo que el servicio entregue, sea la semilla Base32
o la dirección `otpauth://` completa que hay detrás del código QR, con su algoritmo,
dígitos y periodo.

En la bóveda aparece el código con los segundos que le quedan y un botón de copiar.
El código sale por la misma vía que la contraseña: fuera del historial del
portapapeles y borrado automáticamente, sin pasar nunca del momento en que caduca.

La implementación sigue el RFC 6238 y está verificada contra los vectores de
referencia del propio RFC para SHA-1, SHA-256 y SHA-512. Un segundo factor que
produce códigos plausibles pero incorrectos es peor que no tenerlo: el usuario solo
se entera cuando el servicio los rechaza.

Una semilla que no se puede interpretar se rechaza al guardar, en lugar de aceptarse
para mostrar después un código inservible.

## 1.2.0

### Caducidad por entrada

Cada entrada decide cómo envejece, en lugar de heredar siempre el umbral global.

| Valor | Comportamiento |
|---|---|
| Heredar (por defecto) | Usa el umbral global. Es lo que hacían todas las entradas hasta ahora |
| Fecha concreta | Avisa al acercarse la fecha y marca la entrada al pasarla |
| Perpetua | No avisa nunca. Para claves de terceros que no se pueden rotar |

### API keys como tipo propio

Las entradas son ahora inicio de sesión, API key o nota segura, y el editor cambia
de forma según el tipo. La API key añade entorno, prefijo, formato y scopes;
regenerarla archiva la anterior con su fecha de retiro en lugar de perderla. El
medidor de fuerza queda solo para contraseñas humanas.

Generador de claves en Hex, Base64URL o Base32 (Crockford, sin I L O U), con
entropía de 16 a 64 bytes.

### Salud

Seis indicadores: puntuación, débiles, repetidas, antiguas, por caducar y caducadas.
Las entradas perpetuas quedan fuera de todos los avisos de antigüedad.

### Corregido

- Editar una entrada creada antes de la 1.2.0 cerraba la aplicación. El
  deserializador generado construye un inicializador de objeto para las propiedades
  `init`, así que las asignaba aunque el JSON no las trajera y sobrescribía el valor
  por defecto con null. Las colecciones nuevas volvían nulas en todo payload
  anterior. Ahora usan un `set` normal, que solo se llama cuando la propiedad está
  presente.
- La ventana de inicio recortaba su contenido por la derecha. El relleno del
  `ScrollViewer` se aplica al recorte pero no al hueco donde se coloca el contenido,
  así que el panel acababa alineado a la derecha en vez de centrado.
- Minimizar no llegaba al área de notificación cuando la petición venía del botón de
  la barra de tareas o del presentador, que no envían `WM_SYSCOMMAND`.
- Un fallo no controlado terminaba el proceso en silencio, lo que para el usuario era
  una sesión cerrada sin explicación. Ahora queda registrado y, en los manejadores de
  eventos, se informa sin cerrar la sesión.

### Diagnóstico

Los fallos se registran en `%LOCALAPPDATA%\Keyward\logs\keyward.log`. Solo tipo
de excepción, mensaje y pila; nunca contenido de la bóveda.

## 1.1.0

- Diseño adaptable: la ventana se dimensiona en píxeles efectivos y las páginas
  reorganizan sus paneles según el ancho disponible.
- El diálogo de Windows Hello se eleva al frente antes de pedir la verificación.
- El campo de dirección acepta hosts sin esquema, IPs y puertos, no solo URL
  absolutas.
- Minimizar lleva la aplicación al área de notificación, con menú contextual.
- Bloqueo al bloquear la sesión de Windows.
- Instancia única: abrir el acceso directo con la aplicación en la bandeja la
  recupera en lugar de lanzar una segunda copia.
- Las contraseñas copiadas quedan fuera del historial del portapapeles y del
  portapapeles en la nube.

## 1.0.0

Primera versión. Bóveda local cifrada con AES-256-GCM sobre SQLite, autenticación
con la cuenta de Windows, Windows Hello o PIN de aplicación, códigos de recuperación,
generador de contraseñas, auditoría de la bóveda, importación y exportación cifradas,
e instalador MSI por usuario.
