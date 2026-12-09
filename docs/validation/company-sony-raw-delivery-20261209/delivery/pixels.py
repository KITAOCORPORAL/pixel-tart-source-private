"""Decode the actual product output and compare browser previews in oriented sRGB."""
from pathlib import Path
import hashlib
import io
from array import array
from statistics import correlation
from PIL import Image, ImageChops, ImageCms, ImageOps, ImageStat


def require(ok, message):
    if not ok:
        raise ValueError(message)


def one(items, name):
    items = list(items)
    require(len(items) == 1, f'{name}: expected one, found {len(items)}')
    return items[0]


def digest(path):
    with Path(path).open('rb') as file:
        return hashlib.file_digest(file, 'sha256').hexdigest()


def output_image(folder):
    return one((p for p in Path(folder).iterdir() if p.suffix.lower() in {'.png','.jpg','.jpeg','.tif','.tiff'}), str(folder))


def display(source, maximum_edge=None):
    with Image.open(source) as image:
        icc = image.info.get('icc_profile')
        rgb = ImageOps.exif_transpose(image).convert('RGB')
    if icc:
        rgb = ImageCms.profileToProfile(rgb, ImageCms.ImageCmsProfile(io.BytesIO(icc)), ImageCms.createProfile('sRGB'), outputMode='RGB')
    if maximum_edge:
        rgb.thumbnail((maximum_edge, maximum_edge), Image.Resampling.LANCZOS)
    return rgb


def difference(observed, expected, *, same_photo=True):
    # The proxy scales to integer dimensions so permit one pixel of aspect rounding.
    a, b = observed.size, expected.size
    if same_photo:
        require(abs(a[0] - a[1] * b[0] / b[1]) <= 2, 'orientation or aspect ratio changed')
    expected = expected.resize(a, Image.Resampling.LANCZOS) if b != a else expected
    return sum(ImageStat.Stat(ImageChops.difference(observed, expected)).mean) / 3


def texture(a, b):
    def gray(im):
        return list(im.convert('L').resize((48,32),Image.Resampling.BOX).getdata())
    return correlation(gray(a),gray(b))


def native(path):
    """Hash the actual decoded RGB values at source precision, retaining ICC and orientation separately."""
    with Image.open(path) as image:
        meta = dict(format=image.format, size=list(image.size), orientation=image.getexif().get(274,1),
                    iccSHA256=hashlib.sha256(image.info.get('icc_profile',b'')).hexdigest())
        if image.format == 'TIFF':
            tags = image.tag_v2
            bits=tuple(tags.get(258, ()))
            require(bits in ((16,16,16), (8,8,8)) and tags.get(262)==2 and tags.get(284,1)==1 and tags.get(259,1)==1 and tags.get(317,1)==1, 'Expected uncompressed chunky RGB product TIFF')
            offsets, counts = tags[273], tags[279]
            require(len(offsets)==len(counts) and sum(counts)==image.width*image.height*sum(bits)//8,'Incomplete TIFF pixel strips')
            values=hashlib.sha256()
            with open(path,'rb') as file:
                order=file.read(2)
                require(order in (b'II',b'MM'),'Invalid TIFF byte order')
                for offset,length in zip(offsets,counts):
                    file.seek(offset)
                    remaining=length
                    while remaining:
                        chunk=file.read(min(remaining,4*1024*1024))
                        require(len(chunk)==min(remaining,4*1024*1024),'Truncated TIFF strip')
                        if order==b'MM' and bits[0]==16:
                            samples=array('H');samples.frombytes(chunk);samples.byteswap();chunk=samples.tobytes()
                        values.update(chunk);remaining-=len(chunk)
            meta.update(bitDepth=bits[0],nativeRGB=values.hexdigest())
        else:
            if image.format=='PNG':
                with open(path,'rb') as file:
                    header=file.read(26)
                if header[24]==16:
                    import cv2
                    m=cv2.imread(str(path),cv2.IMREAD_UNCHANGED)
                    require(m is not None and m.dtype.name=='uint16' and m.ndim==3 and m.shape[2]==3,'Cannot decode complete PNG16 RGB raster')
                    meta.update(bitDepth=16,nativeRGB=hashlib.sha256(m[:,:,::-1].astype('<u2').tobytes()).hexdigest());return meta
            require(image.format in ('JPEG','PNG') and image.mode=='RGB','Expected 8-bit RGB output')
            meta.update(bitDepth=8,nativeRGB=hashlib.sha256(image.tobytes()).hexdigest())
        return meta
