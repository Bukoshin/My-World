extends Node3D
## Separate display of procedural paper surfaces and folded geometry.

func _ready() -> void:
	var environment := WorldEnvironment.new()
	environment.environment = Environment.new()
	environment.environment.background_mode = Environment.BG_COLOR
	environment.environment.background_color = Color("#d8c6a9")
	environment.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	environment.environment.ambient_light_color = Color("#d3bdab")
	environment.environment.ambient_light_energy = 0.65
	add_child(environment)

	var sunlight := DirectionalLight3D.new()
	sunlight.rotation_degrees = Vector3(-46, -34, 0)
	sunlight.light_color = Color("#ffe4bd")
	sunlight.shadow_enabled = true
	add_child(sunlight)

	var ground := paper(Color("#84936e"), 901)
	var clay := paper(Color("#c5a77f"), 902)
	var bark := paper(Color("#735341"), 903)
	var light_leaf := paper(Color("#9ca969"), 904)
	var dark_leaf := paper(Color("#546e4c"), 905)
	var roof := paper(Color("#a35c46"), 906)
	box(Vector3(0, -0.22, 0), Vector3(12, 0.45, 9), ground)
	box(Vector3(-0.2, 0.03, 1.4), Vector3(1.25, 0.06, 5.2), clay).rotation_degrees.y = -10
	box(Vector3(0.7, 0.58, -1), Vector3(3.0, 1.1, 2.2), clay)
	box(Vector3(0.65, 0.4, 0.115), Vector3(0.58, 0.78, 0.06), bark)
	for side in [-1, 1]:
		var fold := box(Vector3(0.7, 1.37, -1 + side * 0.58), Vector3(3.4, 0.08, 1.45), roof)
		fold.rotation_degrees.x = side * 26.0

	var grove := [Vector3(-3.9, 0, -1.4), Vector3(-3.0, 0, -2.7), Vector3(3.4, 0, -2.1), Vector3(4.0, 0, 1.2)]
	for index in grove.size():
		var origin: Vector3 = grove[index]
		box(origin + Vector3(0, 0.85, 0), Vector3(0.17, 1.7, 0.17), bark).rotation_degrees.z = index * 3 - 5
		for layer in range(3):
			var crown := Vector3((1.9 - layer * 0.35), 0.10, (1.13 - layer * 0.12))
			var card := box(origin + Vector3(0, 1.45 + layer * 0.38, 0), crown, light_leaf if layer == 2 else dark_leaf)
			card.rotation_degrees = Vector3(8 + layer * 7, index * 37 + layer * 52, -7 + index * 4)

	var camera := Camera3D.new()
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = 10.1
	camera.position = Vector3(8.7, 7.3, 10.1)
	add_child(camera)
	camera.look_at(Vector3(0, 0.7, 0))
	camera.make_current()
	print("PAPERCRAFT_STUDY_READY trees=", grove.size())

func paper(tint: Color, seed_value: int) -> StandardMaterial3D:
	var noise := FastNoiseLite.new()
	noise.seed = seed_value
	noise.frequency = 0.075
	var image := Image.create_empty(96, 96, false, Image.FORMAT_RGB8)
	for y in range(96):
		for x in range(96):
			var grain := noise.get_noise_2d(x * 0.65, y * 1.85)
			image.set_pixel(x, y, tint.lerp(Color.WHITE if grain > 0 else Color.BLACK, absf(grain) * 0.14))
	image.generate_mipmaps()
	var material := StandardMaterial3D.new()
	material.albedo_texture = ImageTexture.create_from_image(image)
	material.roughness = 1.0
	material.metallic_specular = 0.08
	return material

func box(at: Vector3, size: Vector3, material: StandardMaterial3D) -> MeshInstance3D:
	var mesh := BoxMesh.new()
	mesh.size = size
	var instance := MeshInstance3D.new()
	instance.mesh = mesh
	instance.material_override = material
	instance.position = at
	add_child(instance)
	return instance
