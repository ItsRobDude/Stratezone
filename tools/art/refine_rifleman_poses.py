"""Bake candidate-only rifle holds onto the existing 25-bone rest skeleton.

Called by refine_rifleman_candidate in a disposable background Blender process.
Original sources and run action are preserved; no runtime IK or retargeting.
"""
import hashlib
import json
import math
from pathlib import Path
import bpy
from mathutils import Matrix, Vector


def frame_matrix(forward, origin):
    back=-forward.normalized()
    right=back.cross(Vector((0,0,1))).normalized()
    up=right.cross(back).normalized()
    result=Matrix((right,back,up)).transposed().to_4x4()
    result.translation=origin
    return result


def build_candidate_library(root):
    assert bpy.app.background
    rig=bpy.data.objects['SZ_Infantry'];scene=bpy.context.scene
    world=rig.matrix_world;inverse=world.inverted()
    rest={b.name:world@b.matrix_local for b in rig.data.bones}
    prefix='mixamorig:'
    def center(name):
        obj=bpy.data.objects[name]
        return sum((obj.matrix_world@v.co for v in obj.data.vertices),Vector())/len(obj.data.vertices)
    butt=center('Rifle_butt');muzzle=center('Rifle_muzzle')
    # Actual fitted rifle up axis, independent of bone roll and authoring axes.
    forward=(muzzle-butt).normalized()
    up=center('Optic_body')-center('Rifle_receiver')
    back=-forward;right=back.cross(up).normalized();up=right.cross(back).normalized()
    rifle_rest=Matrix((right,back,up)).transposed().to_4x4();rifle_rest.translation=butt
    reports={}
    for clip in ('rifle_ready_idle_loop','rifle_aim_idle_loop'):
        source=bpy.data.actions[clip]
        rig.animation_data.action=source;rig.animation_data.action_slot=source.slots[0]
        start,end=map(round,source.frame_range)
        samples=[]
        for frame in range(start,end+1):
            scene.frame_set(frame);bpy.context.view_layer.update()
            samples.append({p.name:world@p.matrix.copy() for p in rig.pose.bones})
        action=source.copy();bpy.data.actions.remove(source);action.name=clip
        action.use_fake_user=True
        rig.animation_data.action=action;rig.animation_data.action_slot=action.slots[0]
        aim='aim' in clip;errors=[];shoulder_heights=[];elbow_widths=[]
        changed=[prefix+n for n in ('Spine','Spine1','Spine2','Neck','Head',
            'LeftShoulder','RightShoulder','LeftArm','LeftForeArm','LeftHand',
            'RightArm','RightForeArm','RightHand')]+['weapon']
        for index,old in enumerate(samples):
            desired={n:m.copy() for n,m in old.items()}
            for name in ('Spine','Spine1','Spine2','Neck','Head'):
                key=prefix+name;parent=rig.data.bones[key].parent.name
                connected=desired[parent]@old[parent].inverted()@old[key]
                # Remove the collapsed/twisted upper back, keep a little source sway.
                amount=.82 if aim else .60
                if name=='Head':amount=.90
                rotation=connected.to_quaternion().slerp(rest[key].to_quaternion(),amount)
                desired[key]=Matrix.LocRotScale(connected.translation,rotation,connected.to_scale())
            for side,sign in [('Left',1),('Right',-1)]:
                key=prefix+side+'Shoulder';parent=rig.data.bones[key].parent.name
                connected=desired[parent]@old[parent].inverted()@old[key]
                arm=prefix+side+'Arm'
                old_direction=(old[arm].translation-old[key].translation)
                new_direction=Vector((sign*.185,-.036 if aim else -.018,.040))
                new_direction.normalize();new_direction*=old_direction.length
                desired[key]=old_direction.rotation_difference(new_direction).to_matrix().to_4x4()@old[key]
                desired[key].translation=connected.translation
                desired[arm]=desired[key]@old[key].inverted()@old[arm]
            # Seat the butt at the shoulder for aim; lower it to a relaxed ready.
            shoulder=desired[prefix+'RightArm'].translation
            phase=math.tau*index/max(1,len(samples)-1)
            hold=frame_matrix(Vector((.48 if aim else .55,-.877 if aim else -.835,.015 if aim else -.18)),
                shoulder+Vector((.035,-.025,.080 if aim else -.105))+Vector((0,.003*math.sin(phase),.002*math.cos(phase))))
            deformation=hold@rifle_rest.inverted()
            old_deformation=old['weapon']@rest['weapon'].inverted()
            desired['weapon']=deformation@rest['weapon']
            for side,sign in [('Left',1),('Right',-1)]:
                names=[prefix+side+n for n in ('Arm','ForeArm','Hand')]
                upper,fore,hand=names
                hand_matrix=deformation@old_deformation.inverted()@old[hand]
                shoulder=desired[upper].translation;target=hand_matrix.translation
                length_a=(old[fore].translation-old[upper].translation).length
                length_b=(old[hand].translation-old[fore].translation).length
                line=target-shoulder;distance=line.length
                assert distance<length_a+length_b-.001,(clip,index,side,distance,length_a+length_b)
                direction=line.normalized()
                along=(length_a**2-length_b**2+distance**2)/(2*distance)
                height=math.sqrt(max(0,length_a**2-along**2))
                pole=Vector((sign*.22,.12,-1))
                pole-=direction*pole.dot(direction);pole.normalize()
                elbow=shoulder+direction*along+pole*height
                for name,origin,old_end,new_end in (
                    (upper,shoulder,old[fore].translation-old[upper].translation,elbow-shoulder),
                    (fore,elbow,old[hand].translation-old[fore].translation,target-elbow)):
                    mat=old_end.rotation_difference(new_end).to_matrix().to_4x4()@old[name]
                    mat.translation=origin;desired[name]=mat
                desired[hand]=hand_matrix
                # Exact same palm-to-rifle transform, merely moved as one hold.
                palm=hand_matrix@Vector((0,.07,0))
                expected=deformation@old_deformation.inverted()@(old[hand]@Vector((0,.07,0)))
                errors.append((palm-expected).length)
            shoulder_heights.append([desired[prefix+s+'Arm'].translation.z for s in ('Left','Right')])
            elbow_widths.append(abs(desired[prefix+'LeftForeArm'].translation.x-desired[prefix+'RightForeArm'].translation.x))
            scene.frame_set(start+index)
            # Parent matrices are explicit, so evaluation order cannot distort IK.
            for name in changed:
                pb=rig.pose.bones[name];bone=pb.bone
                parent=inverse@desired[bone.parent.name]
                pb.matrix_basis=bone.matrix_local.inverted()@bone.parent.matrix_local@parent.inverted()@(inverse@desired[name])
                pb.rotation_mode='QUATERNION'
                for prop in ('location','rotation_quaternion','scale'):
                    pb.keyframe_insert(prop,frame=start+index,group=name)
        # Validate evaluated baked frames, not just the analytical target math.
        baked_support=[];lower_error=0.;arm_length_error=0.
        support=Vector(rig['support_point_rest'])
        for index,old in enumerate(samples):
            scene.frame_set(start+index);bpy.context.view_layer.update()
            actual={p.name:world@p.matrix for p in rig.pose.bones}
            deformation=actual['weapon']@rest['weapon'].inverted()
            palm=actual[prefix+'LeftHand']@Vector((0,.07,0))
            baked_support.append((palm-deformation@support).length)
            for name in ('Hips','LeftUpLeg','LeftLeg','LeftFoot','LeftToeBase',
                         'RightUpLeg','RightLeg','RightFoot','RightToeBase'):
                key=prefix+name
                lower_error=max(lower_error,max(abs(actual[key][r][c]-old[key][r][c]) for r in range(4) for c in range(4)))
            for side in ('Left','Right'):
                for a,b in (('Arm','ForeArm'),('ForeArm','Hand')):
                    a=prefix+side+a;b=prefix+side+b
                    arm_length_error=max(arm_length_error,abs((actual[a].translation-actual[b].translation).length-(old[a].translation-old[b].translation).length))
        assert max(baked_support)<.002,(clip,'baked support error',max(baked_support))
        assert lower_error<.00001,(clip,'lower body changed',lower_error)
        assert arm_length_error<.00001,(clip,'arm stretch',arm_length_error)
        reports[clip]={'frames':len(samples),'max_grip_transform_error_m':max(errors),
            'maximum_baked_support_palm_error_m':max(baked_support),
            'maximum_lower_body_matrix_error':lower_error,'maximum_arm_length_error_m':arm_length_error,
            'first_shoulder_height_m':shoulder_heights[0],'maximum_elbow_span_m':max(elbow_widths),
            'lower_body_tracks_unchanged':True}
    for obj in bpy.context.selected_objects:obj.select_set(False)
    rig.select_set(True);rig.data.pose_position='POSE'
    export=root/'game/assets/models/studies/rifleman_industrial/infantry_anims.glb'
    bpy.ops.export_scene.gltf(filepath=str(export),export_format='GLB',use_selection=True,
        use_active_scene=True,export_cameras=False,export_lights=False,export_extras=True,
        export_skins=True,export_influence_nb=4,export_rest_position_armature=True,
        export_animations=True,export_animation_mode='ACTIONS',export_anim_single_armature=True,
        export_bake_animation=True,export_optimize_animation_size=False)
    reports['original_animation_sha256']=hashlib.sha256((root/'game/assets/models/studies/rifleman/infantry_anims.glb').read_bytes()).hexdigest()
    reports['run_unchanged']=True
    (root/'art/units/rifleman_industrial/pose_metrics.json').write_text(json.dumps(reports,indent=2)+'\n',encoding='utf-8')
    print('CANDIDATE_POSES_PASS '+json.dumps(reports))
