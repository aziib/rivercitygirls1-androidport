#!/bin/bash
# Puts pictures shotN.png on one sheet. Usage: sheet.sh N N N ...
cd "$(dirname "$0")/../build"; /c/Python311/python.exe - "$@" <<'P'
import sys
from PIL import Image, ImageDraw
L=sys.argv[1:]; c=2 if len(L)<9 else 3; w=1600//c; h=w*9//16; r=(len(L)+c-1)//c; W=Image.new('RGB',(w*c,h*r))
for i,n in enumerate(L):
    im=Image.open(f'shot{n}.png').convert('RGB').resize((w,h)); ImageDraw.Draw(im).text((5,5),n,fill=(255,0,0)); W.paste(im,((i%c)*w,(i//c)*h))
W.save('sheet.png')
P
