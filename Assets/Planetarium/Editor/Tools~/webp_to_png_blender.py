import bpy, sys, os
argv = sys.argv[sys.argv.index('--')+1:]
src, dst = argv[0], argv[1]
img = bpy.data.images.load(src)
print('SIZE', os.path.basename(src), img.size[0], img.size[1])
img.filepath_raw = dst
img.file_format = 'PNG'
img.save()
