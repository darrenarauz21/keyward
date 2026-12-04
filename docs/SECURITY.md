# Seguridad

## Jerarquía de claves

```
credencial del usuario
  (contraseña de Windows │ firma de Windows Hello │ PIN de Keyward)
        │
        │  PBKDF2-HMAC-SHA512, 600 000 iteraciones, salt de 32 bytes
        ▼
    entropía (32 bytes)
        │
        │  DPAPI, ámbito CurrentUser, usando esa entropía
        ▼
    clave de datos (256 bits, aleatoria)
        │
        │  AES-256-GCM, nonce de 12 bytes por registro, tag de 16 bytes
        ▼
    payload de cada entrada
```

Consecuencias directas:

- El archivo no se puede abrir en otro perfil de Windows ni en otro equipo: falta
  la mitad DPAPI.
- Tampoco se puede abrir sin la credencial: falta la entropía.
- Cambiar la contraseña de Windows **no** obliga a recifrar los datos: basta con
  volver a envolver la clave de datos.

## Algoritmos y parámetros

| Uso | Algoritmo | Parámetro |
|---|---|---|
| Cifrado de payloads | AES-256-GCM | nonce 12 B, tag 16 B |
| Derivación de clave | PBKDF2-HMAC-SHA512 | 600 000 iteraciones |
| Derivación para archivos y códigos | PBKDF2-HMAC-SHA512 | 310 000 iteraciones |
| Aleatoriedad | CSPRNG del sistema | `RandomNumberGenerator` |
| Sellado de la clave | DPAPI `CurrentUser` | entropía derivada |

No se usa ningún generador pseudoaleatorio no criptográfico para nada que toque
secretos, incluido el barajado del generador de contraseñas.

## Integridad

Cada payload se sella con *associated data* `keyward.<ámbito>.<id>`. Mover un blob
de una fila a otra, o alterar un byte, hace fallar la verificación GCM y produce
`VaultIntegrityException` en lugar de devolver datos corruptos.

`vault_metadata.key_check` guarda una constante conocida sellada con la clave de
datos. Tras abrir la clave se comprueba en tiempo constante; si no coincide, la
bóveda se declara corrupta y no se abre.

## Códigos de recuperación

Seis códigos de un solo uso, alfabeto tipo Crockford (sin `I`, `L`, `O` ni `U`),
tres grupos de cinco caracteres: unos 73 bits de entropía por código.

Cada código sella **su propia copia** de la clave de datos con AES-256-GCM bajo
PBKDF2 del código, **sin DPAPI**. Esa es la diferencia deliberada con el resto del
sistema y tiene dos caras:

- Recuperas la bóveda aunque cambies la contraseña de Windows, restablezcas
  Windows Hello, reinstales el sistema o muevas el archivo a otro equipo.
- Un código robado, junto con el archivo, abre la bóveda por sí solo.

Por eso se muestran una sola vez, nunca se guardan en claro y la aplicación insiste
en almacenarlos fuera del equipo. Al canjear uno se marca como usado y se emite un
juego nuevo.

## Manejo de secretos en memoria

- La clave de datos vive únicamente en `VaultSession`, dentro de un `SecureBuffer`
  que se pone a cero al bloquear.
- Las entropías, claves derivadas y textos en claro intermedios se limpian con
  `CryptographicOperations.ZeroMemory` en bloques `finally`.
- La contraseña de Windows se copia a memoria no administrada solo el tiempo
  necesario para `LogonUserW` y se sobrescribe y libera acto seguido.
- Los `PasswordBox` se vacían al cerrar cada ventana o diálogo.

Limitación conocida: .NET no garantiza que una cadena administrada no se haya
copiado o paginado antes de limpiarla. La mitigación real es el bloqueo automático
y ventanas de desbloqueo cortas, no la esperanza de borrar cada copia.

## Bloqueo automático y portapapeles

- Bloqueo por inactividad configurable (0 lo desactiva). Al bloquear se borra la
  clave y se limpia el portapapeles.
- Toda contraseña copiada se borra del portapapeles tras el plazo configurado,
  con cuenta atrás visible.
- Cerrar la ventana bloquea la bóveda; una excepción no controlada también.

## Archivos exportados

```
["KLBK0001":8][salt:32][iteraciones:4 LE][payload sellado]
```

El payload es AES-256-GCM bajo PBKDF2 de la frase de paso (mínimo 12 caracteres).
Es portable a propósito: no depende de Windows ni de DPAPI. La frase de paso no se
guarda en ningún sitio y no se puede recuperar.

## Superficie de ataque y límites

Lo que el diseño **sí** protege:

- Robo del archivo `keyward.db` (aislado, sin el perfil de Windows).
- Copia del disco o de una copia de seguridad.
- Lectura por otro usuario del mismo equipo.
- Manipulación del archivo por un tercero.

Lo que **no** puede proteger, y conviene decir sin rodeos:

- Un atacante que ya ejecuta código con tu sesión iniciada y la bóveda abierta.
  Puede leer la memoria del proceso.
- Un *keylogger* o malware con privilegios de usuario.
- Un `keyward.db` borrado sin copia de seguridad: no hay servidor del que
  restaurar.
- Un código de recuperación filtrado junto con el archivo.

## Decisiones deliberadas

- **Sin telemetría, sin red.** La aplicación no abre ninguna conexión saliente.
- **Sin elevación.** El instalador es por usuario y el manifiesto pide `asInvoker`.
- **Sin secretos en el código.** No hay claves, sales ni cadenas de conexión
  embebidas; todo lo sensible se genera en el primer arranque.
- **Sin SQLCipher.** El cifrado se aplica campo a campo con AES-GCM autenticado, lo
  que evita una dependencia nativa adicional y mantiene la integridad por registro.
- **PBKDF2 en lugar de Argon2id.** PBKDF2 forma parte de .NET y no añade
  dependencias. Argon2id sería preferible frente a ataques con GPU; migrar
  significa añadir una implementación de `IKeyDerivationService`, subir la versión
  de esquema y volver a envolver la clave, sin recifrar los datos.

## Reportar un problema

Si encuentras un fallo de seguridad, descríbelo con pasos de reproducción antes de
publicarlo.
