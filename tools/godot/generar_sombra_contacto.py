# -*- coding: utf-8 -*-
"""
generar_sombra_contacto.py - Sombra de contacto ovalada bajo los pies de Isaac (sin librerias).

Escribe assets/texturas/T_Sombra_Contacto.png: mancha ovalada de 48 x 48 px, negra con
caida suave (mas opaca al centro, transparente en el borde), con un leve tramado en el
anillo exterior para que la caida no se vea como un degradado perfecto (mismo truco que
la mancha de la explosion en generar_arte_bomba.py). Se usa en un quad chico (Sombra en
scenes/player/jugador.tscn) para que Isaac se vea apoyado en el piso aunque la luz
direccional de la sala no marque bien el contacto.

Uso, desde la raiz del repo: python tools/godot/generar_sombra_contacto.py
"""
import math, os, random, struct, zlib

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DIR_TEX = os.path.join(RAIZ, "assets", "texturas")

NEGRO = (10, 7, 5)
VACIO = (0, 0, 0, 0)


def guardar_png(carpeta, nombre, pix):
    alto, ancho = len(pix), len(pix[0])
    crudo = b"".join(b"\x00" + bytes(c for p in fila for c in p) for fila in pix)
    def bloque(tipo, datos):
        return struct.pack(">I", len(datos)) + tipo + datos + struct.pack(">I", zlib.crc32(tipo + datos) & 0xffffffff)
    png = b"\x89PNG\r\n\x1a\n" + bloque(b"IHDR", struct.pack(">IIBBBBB", ancho, alto, 8, 6, 0, 0, 0))
    png += bloque(b"IDAT", zlib.compress(crudo, 9)) + bloque(b"IEND", b"")
    os.makedirs(carpeta, exist_ok=True)
    ruta = os.path.join(carpeta, nombre)
    with open(ruta, "wb") as f:
        f.write(png)
    return ruta


def sombra_contacto():
    tam = 48
    rnd = random.Random(7)
    img = [[VACIO] * tam for _ in range(tam)]
    cx, cy = (tam - 1) / 2.0, (tam - 1) / 2.0
    # Un poco mas ancha que alta (ovalada vista desde arriba, como la sombra de un cuerpo redondo).
    rx, ry = tam * 0.46, tam * 0.36
    for y in range(tam):
        for x in range(tam):
            dx, dy = (x - cx) / rx, (y - cy) / ry
            d = math.hypot(dx, dy)  # 0 = centro, 1 = borde de la elipse
            if d < 0.55:
                a = 165
            elif d < 0.8:
                a = 120
            elif d < 1.0:
                # Tramado en el aro exterior: se deshace en vez de cortar en seco.
                a = 70 if (x + y) % 2 == 0 or rnd.random() < 0.4 else 40
            else:
                continue
            img[y][x] = (NEGRO[0], NEGRO[1], NEGRO[2], a)
    return guardar_png(DIR_TEX, "T_Sombra_Contacto.png", img)


if __name__ == "__main__":
    print("Sombra de contacto:", sombra_contacto())
