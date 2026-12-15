import glob,os,sys
from PIL import Image
from multiprocessing import Pool
T='../unitypkg/Assets/Textures'
def job(f):
    try:
        with Image.open(f) as im:
            if im.mode!='RGBA': return None
            a=im.getchannel('A')
            folder,name=os.path.split(f)
            out=os.path.join(folder,name.replace('_normal_specular','_metallic_smoothness'))
            Image.merge('LA',(Image.new('L',im.size,0),a)).save(out,compress_level=6)
            return out
    except (OSError, ValueError, SyntaxError, Image.DecompressionBombError) as e:
        return (f, str(e))
if __name__=='__main__':
    fs=glob.glob(T+'/**/*_normal_specular*.png',recursive=True)
    with Pool(2) as p: r=p.map(job,fs)
    errors=[x for x in r if isinstance(x,tuple)]
    for path, error in errors: print(f'{path}: {error}',file=sys.stderr)
    print(sum(isinstance(x,str) for x in r))
    if errors: sys.exit(1)
