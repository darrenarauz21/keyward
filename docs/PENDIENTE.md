# Pendiente

Estado a la versión 1.4.0. Lo que sigue no está implementado: no hay código a medias
en el repositorio para ninguno de estos puntos.

## Compartir claves entre compañeros (fase 4)

Aplicada por completo: identidad y nivel 0 en 1.5.0, nivel 1 (LAN) en 1.6.0.

### Identidad — aplicado

Semilla de 32 bytes guardada en la bóveda bajo la DEK existente, de la que derivan la
clave de firma y la de acuerdo. Cifrado por mensaje con clave efímera, HKDF y el
AES-256-GCM que ya usa el vault; firma sobre el texto cifrado para autenticar al
emisor.

Decisión tomada y verificada en .NET 10: **P-256 nativo, sin capa de abstracción**.
Ed25519 y X25519 serían la elección natural, pero se comprobó que .NET 10 no los trae
ni como tipo (`System.Security.Cryptography.Ed25519` y `X25519` no existen) ni como
curva con nombre (los OID 1.3.101.112 y 1.3.101.110 lanzan PlatformNotSupportedException
en CNG). `ECDsa` y `ECDiffieHellman` sobre P-256 sí son nativos, así que se usan
directamente: una interfaz para cambiar de algoritmo sería sobreingeniería mientras no
haya un segundo algoritmo al que cambiar.

### Nivel 0 — archivo cifrado, sin red — aplicado

Archivo `.klshare` cifrado a la clave pública del destinatario y firmado con la
propia. Se envía por el canal que el equipo ya use. No hace falta compartir ninguna
frase de paso.

Formato: cabecera con las tres claves largas y la efímera, texto cifrado AES-256-GCM
ligado a esa cabecera como datos asociados, y firma ECDSA al final. La clave del
destinatario viaja en claro a propósito, para que un archivo que no puedes abrir lo
diga de inmediato en vez de tras un descifrado fallido.

### Nivel 1 — LAN — aplicado

Descubrimiento en la red local y conexión TCP directa con autenticación mutua. Sin
servidor. Solo dentro de la misma red.

**Desviación deliberada:** baliza UDP multicast en lugar de mDNS. La pregunta que hay
que responder es «qué máquinas de esta red tienen Keyward», no mantener un directorio
de servicios; un respondedor DNS-SD habría sido cientos de líneas más o una dependencia
externa para la misma respuesta.

La vinculación usa ocho dígitos derivados del intercambio, que **los dos equipos
muestran y los dos confirman**. Que uno teclee y el otro solo acepte no sirve: con
alguien en medio, cada lado ve un código distinto, así que quien teclea lo detecta pero
quien solo pulsó aceptar ya se vinculó con el atacante. Y teclear un código que tu
propia pantalla muestra no prueba nada.

El descubrimiento solo corre mientras la pantalla de red está abierta: anunciar «esta
máquina tiene una bóveda» es una revelación pequeña pero real.

### Innegociables — cumplidos en el motor, pendientes de superficie

- **Huella de verificación** derivada de ambas identidades y simétrica: las claves se
  ordenan antes de resumir, así que los dos lados leen los mismos diez grupos de cinco
  dígitos sin acordar quién va primero. Un contacto nace **sin verificar**.
- **Rotar identidad es ruidoso**: `RotateAsync` borra la verificación de todos los
  contactos, que vuelven a aparecer como sin verificar.
- **Rotar sesión es gratis**: cada mensaje lleva su propia clave efímera.
- **Procedencia y revocación**: `share_events` registra qué entrada fue a qué contacto
  y cuándo. Deliberadamente **sin clave foránea a contactos**: borrar a alguien no puede
  borrar el registro de lo que se llevó, que es justo la lista de lo que hay que rotar.

La interfaz los hace cumplir: importar exige marcar que sabes quién envía, verificar
exige marcar que comparaste los dígitos fuera de la aplicación, y enviar a alguien sin
verificar avisa antes de hacerlo.

### Nivel 2 — aplazado por decisión

P2P por Internet. Necesita punto de encuentro y casi siempre relay por NAT. Se
analizará por separado; la decisión relevante no será "servidor sí o no" sino qué
puede ver ese servidor, y la respuesta tiene que ser: solo bytes cifrados.

## Resto de la fase 3

| Punto | Estado | Nota |
|---|---|---|
| Búsqueda global con Ctrl+Shift+K | Sin empezar | Atajo del sistema que abre la búsqueda desde la bandeja sin restaurar la ventana. Depende de que el icono de bandeja funcione de forma fiable |
| JumpList en el icono anclado | Sin empezar | Requiere primero que la aplicación acepte argumentos de línea de comandos. El camino está abierto porque la instancia única ya existe |

## Deuda conocida

- El flujo de **Windows Hello** nunca se ha ejercitado en ejecución. Está escrito y
  compila; no está verificado con un lector real.
- El **icono de bandeja** no se ha visto funcionar. Desde 1.4.0 solo aparece al cerrar
  la ventana con la equis. Si el shell rechazara el icono, la ventana se cierra de
  verdad en lugar de esconderse sin salida, y el fallo queda en el registro; el camino
  correcto sigue sin confirmarse en el equipo.
- El **TOTP** está verificado contra los vectores del RFC 6238, no contra un servicio
  real. Falta probarlo con una cuenta de verdad.
- El **instalador en español** (`Language="3082"` y `-culture es-ES`) no se ha
  generado todavía; si WiX no encontrara la cultura, fallaría al empaquetar.

## Fuera de alcance por decisión

- **Actualización por red.** Solo MSI. La aplicación no abre ninguna conexión
  saliente, y eso es una propiedad de seguridad, no una carencia.
- **Sincronización en la nube.** La bóveda vive en este equipo.
