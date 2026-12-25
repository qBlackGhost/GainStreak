#!/bin/zsh
# Renders the Google Play icon and banner into ../google-play
set -e
here=${0:A:h}; out=${here:h}/google-play; mkdir -p $out
chrome="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"; tmp=$(mktemp -d)
one() { perl -e 'alarm 45; exec @ARGV' $chrome --headless=new --user-data-dir=$tmp/$1 --allow-file-access-from-files --hide-scrollbars \
  --force-device-scale-factor=4 --virtual-time-budget=4000 --window-size=$3,$4 --screenshot=$out/$2 "file://$here/play-graphics.html?g=$1" 2>/dev/null || true }
one icon icon-512.png 512 512 & one banner feature-graphic-1024x500.png 1024 500 & wait
sips -z 512 512 $out/icon-512.png >/dev/null; sips -z 500 1024 $out/feature-graphic-1024x500.png >/dev/null   # drawn at 4x for smooth edges
# Play asks for a 32-bit icon: add an opaque alpha channel to Chrome's 24-bit file
python3 - $out/icon-512.png <<'P'
import struct,sys,zlib
f=sys.argv[1];d=open(f,'rb').read();i=8;idat=b''
while i<len(d):
    n,t=struct.unpack('>I4s',d[i:i+8]);b=d[i+8:i+8+n];i+=n+12
    if t==b'IHDR':w,h,bits,kind=struct.unpack('>IIBB',b[:10])
    if t==b'IDAT':idat+=b
if kind==2:
    assert bits==8
    raw=zlib.decompress(idat);s=w*3;prev=bytearray(s);out=b''
    for y in range(h):
        k=raw[y*(s+1)];r=bytearray(raw[y*(s+1)+1:(y+1)*(s+1)])
        for x in range(s):
            a=r[x-3] if x>2 else 0;u=prev[x];c=prev[x-3] if x>2 else 0
            if k==1:v=a
            elif k==2:v=u
            elif k==3:v=(a+u)//2
            elif k==4:
                q=a+u-c;pa,pb,pc=abs(q-a),abs(q-u),abs(q-c);v=a if pa<=pb and pa<=pc else u if pb<=pc else c
            else:v=0
            r[x]=(r[x]+v)&255
        prev=r;out+=b'\0'+b''.join(bytes(r[x:x+3])+b'\xff' for x in range(0,s,3))
    ch=lambda t,b:struct.pack('>I',len(b))+t+b+struct.pack('>I',zlib.crc32(t+b))
    open(f,'wb').write(d[:8]+ch(b'IHDR',struct.pack('>IIBBBBB',w,h,8,6,0,0,0))+ch(b'sRGB',b'\0')+ch(b'IDAT',zlib.compress(out,9))+ch(b'IEND',b''))
P
sips -g pixelWidth -g pixelHeight -g hasAlpha $out/*.png
