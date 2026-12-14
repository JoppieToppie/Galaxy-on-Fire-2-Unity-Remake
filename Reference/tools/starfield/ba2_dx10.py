import struct, sys, os, zlib, ntpath
# BTDX v3 DX10 extractor: writes a DDS (DX10 header) for one texture; LZ4 block decoder in pure Python.
def lz4_block(src, usz):
    dst=bytearray(); i=0; n=len(src)
    while i<n:
        tok=src[i]; i+=1; ll=tok>>4; ml=tok&15
        if ll==15:
            while True:
                if i>=n: raise ValueError("truncated LZ4 extension")
                b=src[i]; i+=1; ll+=b
                if b!=255: break
        if i+ll>n or len(dst)+ll>usz: raise ValueError("invalid LZ4 literal length")
        dst+=src[i:i+ll]; i+=ll
        if i>=n: break
        if i+2>n: raise ValueError("truncated LZ4 offset")
        off=src[i]|(src[i+1]<<8); i+=2
        if not 0<off<=len(dst): raise ValueError("invalid LZ4 offset")
        if ml==15:
            while True:
                if i>=n: raise ValueError("truncated LZ4 extension")
                b=src[i]; i+=1; ml+=b
                if b!=255: break
        ml+=4; start=len(dst)-off
        if len(dst)+ml>usz: raise ValueError("oversized LZ4 match")
        for k in range(ml): dst.append(dst[start+k])
    if len(dst)!=usz: raise ValueError("short LZ4 output")
    return bytes(dst)
def dds_header(w,h,mips,dxgi,cube):
    flags=0x1|0x2|0x4|0x1000|(0x20000 if mips>1 else 0)
    if 70<=dxgi<=84 or 94<=dxgi<=99:
        block=8 if 70<=dxgi<=72 or 79<=dxgi<=81 else 16
        pitch=max(1,(w+3)//4)*max(1,(h+3)//4)*block
        flags|=0x80000   # DDSD_LINEARSIZE
    else:
        # Bits per pixel for ordinary single-plane DXGI formats.
        if 1<=dxgi<=4: bits=128
        elif 5<=dxgi<=8: bits=96
        elif 9<=dxgi<=22: bits=64
        elif 23<=dxgi<=47 or dxgi==67 or 87<=dxgi<=93: bits=32
        elif 48<=dxgi<=59 or dxgi in (85,86,115): bits=16
        elif 60<=dxgi<=65: bits=8
        elif dxgi==66: bits=1
        else: bits=None
        if bits:
            pitch=(w*bits+7)//8
        elif dxgi in (68,69,107): pitch=((w+1)//2)*4
        elif dxgi in (108,109): pitch=((w+1)//2)*8
        else: pitch=0   # unknown or planar: don't advertise a guessed pitch
        if pitch: flags|=0x8   # DDSD_PITCH
    hdr=struct.pack('<4sIIIIIII',b'DDS ',124,flags,h,w,pitch,0,mips)+b'\0'*44
    hdr+=struct.pack('<II4sIIIII',32,4,b'DX10',0,0,0,0,0)
    caps2=0xFE00 if cube else 0
    hdr+=struct.pack('<IIIII',0x1000|(0x400008 if mips>1 else 0)|(0x8 if cube else 0),caps2,0,0,0)
    hdr+=struct.pack('<IIIII',dxgi,3,4 if cube else 0,1,0)
    return hdr
p,outdir=sys.argv[1],sys.argv[2]; subs=[s.lower() for s in sys.argv[3:]]
root=os.path.realpath(outdir)
with open(p,'rb') as f:
    magic,ver,typ,count,nto=struct.unpack('<4sI4sIQ',f.read(24)); assert typ==b'DX10'
    f.seek(nto); names=[]
    for i in range(count):
        n=struct.unpack('<H',f.read(2))[0]
        raw=f.read(n)
        if len(raw)!=n: raise ValueError('truncated BA2 name')
        names.append(raw.decode('latin1'))
    # find header size: v3 has 12 extra bytes
    for hdr in (24,32,36):
        f.seek(hdr); e=f.read(24); nchunks=e[13]; chunkhdrlen=struct.unpack('<H',e[14:16])[0]
        f.seek(hdr+24); c=f.read(24)
        if struct.unpack('<I',c[20:24])[0]==0xBAADF00D: break
    f.seek(32); comp=struct.unpack('<I',f.read(4))[0]
    print(f'v{ver} count={count} hdr={hdr} compression field={comp}')
    f.seek(hdr); ents=[]
    for i in range(count):
        e=f.read(24); nh,ext,dh,unk8,nchunks,chl,hgt,wid,mips,fmt,flags=struct.unpack('<I4sIBBHHHBBH',e)
        chunks=[struct.unpack('<QIIHHI',f.read(24)) for k in range(nchunks)]
        ents.append((hgt,wid,mips,fmt,flags,chunks))
    for n,(hgt,wid,mips,fmt,flags,chunks) in zip(names,ents):
        if subs and not any(s in n.lower() for s in subs): continue
        data=b''
        for off,psz,usz,m0,m1,al in chunks:
            f.seek(off); raw=f.read(psz if psz else usz)
            if psz:
                try: d=zlib.decompress(raw); how='zlib'
                except Exception: d=lz4_block(raw,usz); how='lz4'
            else: d=raw; how='raw'
            assert len(d)==usz,(n,len(d),usz); data+=d
        cube=bool(flags&0x1)
        name=n.replace('\\','/')
        o=os.path.realpath(os.path.join(root,name))
        if ntpath.splitdrive(name)[0] or name.startswith('/') or o==root or os.path.commonpath([root,o])!=root:
            print('skipping invalid output path',repr(n),file=sys.stderr)
            continue
        os.makedirs(os.path.dirname(o),exist_ok=True)
        open(o,'wb').write(dds_header(wid,hgt,mips,fmt,cube)+data)
        print('wrote',n,wid,'x',hgt,'mips',mips,'dxgi',fmt,'flags',hex(flags),how,len(data))
