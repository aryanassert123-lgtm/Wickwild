import glob,sys
from PIL import Image,ImageDraw
fs=sorted(glob.glob(sys.argv[1]+'/Shots/pose/%s_*.png'%sys.argv[2])); W=4; w,h=480,360
o=Image.new('RGB',(W*w,((len(fs)+W-1)//W)*h)); d=ImageDraw.Draw(o)
for i,f in enumerate(fs): o.paste(Image.open(f).resize((w,h)),(i%W*w,i//W*h)); d.text((i%W*w+6,i//W*h+4),f.replace('\\','/').split('/')[-1],fill=(255,255,255))
o.save(sys.argv[3])
