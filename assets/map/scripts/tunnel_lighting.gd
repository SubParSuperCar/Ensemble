extends Path3D

## Swaps daylight for a faint, even glow as the camera nears this path, deep in the tunnel. The terrain casts no
## shadows, so the sun and sky would otherwise light the inside as if there were no rock above.

@export var sky: Sky3D

## How far from the path the lighting starts to change, and how near it has changed in full.
@export_custom(PROPERTY_HINT_NONE, "suffix:m") var outer_distance: float = 60.0
@export_custom(PROPERTY_HINT_NONE, "suffix:m") var inner_distance: float = 16.0

## Replaces Sky3D's ambient energy inside, whatever the time of day.
@export_range(0.0, 16.0, 0.005) var ambient_energy: float = 0.15

var _enclosure: float = 0.0
var _outdoor_ambient_energy: float
var _outdoor_moon_energy: float
var _outdoor_sun_energy: float


func _ready() -> void:
	if not sky:
		set_process(false)
		return

	_outdoor_ambient_energy = sky.ambient_energy
	_outdoor_moon_energy = sky.moon_energy
	_outdoor_sun_energy = sky.sun_energy


func _process(_delta: float) -> void:
	var camera: Camera3D = get_viewport().get_camera_3d()

	if not camera:
		return

	var point: Vector3 = to_local(camera.global_position)
	var distance: float = point.distance_to(curve.get_closest_point(point))
	var enclosure: float = smoothstep(outer_distance, inner_distance, distance)

	if enclosure == 0.0 and _enclosure == 0.0:
		return

	_enclosure = enclosure
	sky.sun_energy = _outdoor_sun_energy * (1.0 - enclosure)
	sky.moon_energy = _outdoor_moon_energy * (1.0 - enclosure)

	# Straight on the environment, as Sky3D's own properties for these start a tween each time they're set. By day, all
	# of the ambient light outdoors is the sky's; the rest is a flat color, dimmer at night, which the inside makes up
	# for.
	var environment: Environment = sky.environment
	var outdoor_sky: float = sky.sky_contribution if sky.is_day() else sky.night_sky_contribution
	var sky_contribution: float = outdoor_sky * (1.0 - enclosure)
	var outdoor_flat: float = _outdoor_ambient_energy * (1.0 - outdoor_sky)
	var inside_flat: float = ambient_energy / environment.ambient_light_color.v

	environment.ambient_light_sky_contribution = sky_contribution
	environment.ambient_light_energy = _outdoor_ambient_energy if enclosure == 0.0 \
		else lerpf(outdoor_flat, inside_flat, enclosure) / (1.0 - sky_contribution)
