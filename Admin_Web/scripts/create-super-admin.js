import { auth, db } from '../src/config/firebase.js';

const uid = process.argv[2];

if (!uid) {
  console.error('Usage: node scripts/create-super-admin.js FIREBASE_UID');
  process.exit(1);
}

async function createSuperAdmin() {
  try {
    const user = await auth.getUser(uid);

    await auth.setCustomUserClaims(uid, {
      ...user.customClaims,
      role: 'super_admin',
    });

    await db.collection('admins').doc(uid).set({
      uid,
      email: user.email,
      name: user.displayName || 'System Owner',
      role: 'super_admin',
      status: 'active',
      createdAt: new Date(),
      updatedAt: new Date(),
    }, { merge: true });

    console.log('Super Admin successfully created!');
    console.log('Email:', user.email);
    console.log('UID:', uid);
  } catch (error) {
    console.error('Failed:', error);
    process.exitCode = 1;
  }
}

createSuperAdmin();